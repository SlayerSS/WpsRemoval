using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WpsRemoval
{
    internal sealed class MainForm : Form
    {
        static readonly Color Navy = Color.FromArgb(27, 42, 64);
        static readonly Color Teal = Color.FromArgb(14, 122, 104);
        static readonly Color Page = Color.FromArgb(236, 239, 244);
        static readonly Color Muted = Color.FromArgb(90, 100, 114);
        static readonly Color Ink = Color.FromArgb(32, 40, 52);
        static readonly Color BannerBg = Color.FromArgb(255, 246, 230);
        static readonly Color BannerFg = Color.FromArgb(92, 62, 16);
        static readonly Color LogBg = Color.FromArgb(24, 32, 44);
        static readonly Color LogFg = Color.FromArgb(214, 220, 230);
        static readonly Color Installed = Color.FromArgb(10, 110, 84);
        static readonly Color Leftover = Color.FromArgb(160, 100, 10);
        static readonly Color NoAccess = Color.FromArgb(140, 50, 40);

        Label _title, _subtitle, _identity, _credit, _banner, _accounts, _summary, _detailsTitle, _logTitle;
        TextBox _details;
        ListView _list;
        Button _rescan, _elevate, _unblock, _remove, _removeAll, _ru, _en, _openLog;
        TableLayoutPanel _left;
        CheckBox _machine, _block, _backup;
        ToolTip _tips;
        RichTextBox _log;
        Timer _timer;
        Font _bold;

        List<ProfileHit> _hits = new List<ProfileHit>();
        List<string> _machineFolders = new List<string>();
        ProfileHit _selected;
        string _tailPath;
        long _tailPos;
        string _lastLog;
        bool _busy;
        bool _binding;

        public MainForm()
        {
            Font = new Font("Segoe UI", 10f);
            _bold = new Font(Font, FontStyle.Bold);
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(1000, 700);
            Size = new Size(1140, 800);
            BackColor = Page;

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Page };
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 200));
            grid.Controls.Add(BuildHeader(), 0, 0);
            grid.Controls.Add(BuildBanner(), 0, 1);
            grid.Controls.Add(BuildBody(), 0, 2);
            grid.Controls.Add(BuildLog(), 0, 3);
            Controls.Add(grid);

            _timer = new Timer { Interval = 300 };
            _timer.Tick += (s, e) => DrainTail();

            _ru.Click += (s, e) => L.Apply(true, true);
            _en.Click += (s, e) => L.Apply(false, true);
            _rescan.Click += (s, e) => { if (!_busy) Scan(); };
            _elevate.Click += (s, e) => Elevate();
            _remove.Click += async (s, e) => await RemoveSelectedAsync();
            _removeAll.Click += async (s, e) => await RemoveAllAsync();
            _unblock.Click += async (s, e) => await UnblockAsync();
            _openLog.Click += (s, e) => OpenLog();
            _machine.CheckedChanged += (s, e) => { ShowDetails(); UpdateButtons(); };
            _list.SelectedIndexChanged += (s, e) =>
            {
                if (_binding) return;
                _selected = _list.SelectedItems.Count == 0 ? null : _list.SelectedItems[0].Tag as ProfileHit;
                ShowDetails();
                UpdateButtons();
            };
            _list.Resize += (s, e) => FitColumns();

            L.Changed += ApplyLanguage;
            Load += (s, e) =>
            {
                _log.BackColor = LogBg;
                _log.ForeColor = LogFg;
                _details.BackColor = Color.White;
                Scan();
            };
            Shown += (s, e) =>
            {
                if (_list.SelectedItems.Count == 0) return;
                _list.SelectedItems[0].Focused = true;
                ActiveControl = _list;
            };
        }

        // ------------------------------------------------------------------ layout

        Panel BuildHeader()
        {
            var header = new Panel { Dock = DockStyle.Fill, BackColor = Navy };
            _title = new Label { AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI", 20f, FontStyle.Bold), Location = new Point(22, 8) };
            _subtitle = new Label { AutoSize = false, ForeColor = Color.FromArgb(214, 222, 234), Font = new Font("Segoe UI", 10f), Location = new Point(24, 50), Size = new Size(700, 22) };
            _identity = new Label { AutoSize = false, ForeColor = Color.FromArgb(170, 184, 204), Font = new Font("Segoe UI", 8.5f), Location = new Point(24, 76), Size = new Size(700, 18) };
            _ru = LangButton();
            _en = LangButton();
            _credit = new Label
            {
                AutoSize = true,
                Text = "Made by Slayer NSK",
                ForeColor = Color.FromArgb(150, 168, 190),
                BackColor = Navy,
                Font = new Font("Segoe UI", 8f)
            };
            header.Controls.AddRange(new Control[] { _title, _subtitle, _identity, _credit, _ru, _en });
            header.Resize += (s, e) =>
            {
                _en.Location = new Point(header.Width - 18 - _en.Width, 28);
                _ru.Location = new Point(_en.Left - 8 - _ru.Width, 28);
                _credit.Location = new Point(header.Width - 18 - _credit.Width, 76);
                _subtitle.Width = Math.Max(200, _ru.Left - 40);
                _identity.Width = Math.Max(120, _credit.Left - 28);
            };
            return header;
        }

        Panel BuildBanner()
        {
            var bar = new Panel { Dock = DockStyle.Fill, BackColor = BannerBg, Padding = new Padding(24, 0, 16, 0) };
            _banner = new Label { Dock = DockStyle.Fill, ForeColor = BannerFg, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9.5f) };
            bar.Controls.Add(_banner);
            return bar;
        }

        Control BuildBody()
        {
            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(16, 12, 16, 10) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 410));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, BackColor = Color.White, Padding = new Padding(12), Margin = new Padding(0, 0, 10, 0) };
            _left.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            _left.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            _left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _left.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            _left.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            _left.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            _accounts = SectionLabel();
            _summary = new Label { Dock = DockStyle.Fill, ForeColor = Muted, Font = new Font("Segoe UI", 9f), TextAlign = ContentAlignment.MiddleLeft };
            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                BorderStyle = BorderStyle.None,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            _list.Columns.Add("", 260);
            _list.Columns.Add("", 110);
            _rescan = FlatButton(false);
            _elevate = FlatButton(false);
            _elevate.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _unblock = FlatButton(false);
            _unblock.Font = new Font("Segoe UI", 9f);
            _unblock.ForeColor = Muted;
            _left.Controls.Add(_accounts, 0, 0);
            _left.Controls.Add(_summary, 0, 1);
            _left.Controls.Add(_list, 0, 2);
            _left.Controls.Add(_elevate, 0, 3);
            _left.Controls.Add(_rescan, 0, 4);
            _left.Controls.Add(_unblock, 0, 5);

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, BackColor = Color.White, Padding = new Padding(18, 12, 18, 12), Margin = new Padding(0) };
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            _detailsTitle = SectionLabel();
            _details = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                ForeColor = Ink,
                Font = new Font("Segoe UI", 10f),
                ScrollBars = ScrollBars.Vertical,
                TabStop = false
            };
            _machine = OptionCheck(true);
            _block = OptionCheck(false);
            _backup = OptionCheck(true);
            _tips = new ToolTip { AutoPopDelay = 14000, InitialDelay = 350, ReshowDelay = 200 };
            _remove = FlatButton(true);
            _removeAll = FlatButton(false);
            right.Controls.Add(_detailsTitle, 0, 0);
            right.Controls.Add(_details, 0, 1);
            right.Controls.Add(_machine, 0, 2);
            right.Controls.Add(_block, 0, 3);
            right.Controls.Add(_backup, 0, 4);
            right.Controls.Add(_remove, 0, 5);
            right.Controls.Add(_removeAll, 0, 6);

            body.Controls.Add(_left, 0, 0);
            body.Controls.Add(right, 1, 0);
            return body;
        }

        Control BuildLog()
        {
            var wrap = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = LogBg, Padding = new Padding(16, 8, 16, 12) };
            wrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            wrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var head = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = LogBg };
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
            _logTitle = new Label { Dock = DockStyle.Fill, ForeColor = LogFg, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            _openLog = new Button { Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, ForeColor = LogFg, BackColor = LogBg, TextAlign = ContentAlignment.MiddleRight, Cursor = Cursors.Hand };
            _openLog.FlatAppearance.BorderSize = 0;
            head.Controls.Add(_logTitle, 0, 0);
            head.Controls.Add(_openLog, 1, 0);
            _log = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9.5f),
                DetectUrls = false,
                ScrollBars = RichTextBoxScrollBars.Vertical
            };
            wrap.Controls.Add(head, 0, 0);
            wrap.Controls.Add(_log, 0, 1);
            return wrap;
        }

        static Label SectionLabel()
        {
            return new Label { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = Navy, TextAlign = ContentAlignment.MiddleLeft };
        }

        static Button LangButton()
        {
            var b = new Button { Size = new Size(96, 32), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            b.FlatAppearance.BorderColor = Color.White;
            return b;
        }

        static CheckBox OptionCheck(bool on)
        {
            return new CheckBox
            {
                Dock = DockStyle.Fill,
                Checked = on,
                Margin = new Padding(0),
                Font = new Font("Segoe UI", 9f),
                ForeColor = Ink,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                UseVisualStyleBackColor = true
            };
        }

        static Button FlatButton(bool primary)
        {
            var b = new Button { Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Margin = new Padding(0, 6, 0, 0), Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.BackColor = primary ? Teal : Color.White;
            b.ForeColor = primary ? Color.White : Navy;
            if (!primary) b.FlatAppearance.BorderColor = Color.FromArgb(190, 198, 210);
            return b;
        }

        // ------------------------------------------------------------------ state

        void Scan()
        {
            try
            {
                _hits = ProfileScan.Load();
                _machineFolders = ProfileScan.MachineFolders();
            }
            catch (Exception ex)
            {
                Logger.Error("scan", ex);
                _hits = new List<ProfileHit>();
                _machineFolders = new List<string>();
            }
            ApplyLanguage();
        }

        void ApplyLanguage()
        {
            Text = L.T("app.title");
            _title.Text = L.T("app.title");
            _subtitle.Text = L.T("app.subtitle");
            _identity.Text = string.Format(L.T("identity"), Admin.CurrentAccount, Admin.IsAdmin ? L.T("role.admin") : L.T("role.user"));
            _banner.Text = L.T("hint");
            _accounts.Text = L.T("sec.accounts");
            _summary.Text = string.Format(L.T("summary"), _hits.Count,
                _hits.Count(h => h.State == WpsState.Installed), _hits.Count(h => h.State == WpsState.Leftovers),
                _hits.Count(h => h.State == WpsState.NoAccess));
            _detailsTitle.Text = L.T("sec.details");
            _rescan.Text = L.T("btn.rescan");
            _elevate.Text = L.T("btn.elevate");
            _tips.SetToolTip(_elevate, L.T("tip.elevate"));
            bool elevate = !Admin.IsAdmin;
            _elevate.Visible = elevate;
            _left.RowStyles[3].Height = elevate ? 42 : 0;
            _unblock.Text = L.T("btn.unblock");
            _remove.Text = L.T("btn.remove");
            _removeAll.Text = string.Format(L.T("btn.removeAll"), _hits.Count(h => h.HasWps));
            _machine.Text = L.T("chk.machine");
            _block.Text = L.T("chk.block");
            _backup.Text = L.T("chk.backup");
            _tips.SetToolTip(_machine, L.T("tip.machine"));
            _tips.SetToolTip(_block, L.T("tip.block"));
            _tips.SetToolTip(_backup, L.T("tip.backup"));
            _logTitle.Text = L.T("sec.log");
            _openLog.Text = L.T("btn.openLog");
            _ru.Text = "Русский";
            _en.Text = "English";
            PaintLang(_ru, L.Russian);
            PaintLang(_en, !L.Russian);
            _list.Columns[0].Text = L.T("col.user");
            _list.Columns[1].Text = L.T("col.state");
            BindList();
            ShowDetails();
            UpdateButtons();
        }

        static void PaintLang(Button button, bool active)
        {
            button.BackColor = active ? Color.White : Navy;
            button.ForeColor = active ? Navy : Color.White;
        }

        static string StateText(WpsState state)
        {
            return state == WpsState.Installed ? L.T("state.installed")
                 : state == WpsState.Leftovers ? L.T("state.leftovers")
                 : state == WpsState.NoAccess ? L.T("state.noAccess")
                 : L.T("state.none");
        }

        void BindList()
        {
            _binding = true;
            try
            {
                string keep = _selected == null ? null : _selected.Sid;
                _list.BeginUpdate();
                _list.Items.Clear();
                ListViewItem pick = null;
                foreach (ProfileHit hit in _hits)
                {
                    var item = new ListViewItem(hit.Account + (hit.IsCurrent ? "  " + L.T("you") : ""));
                    item.SubItems.Add(StateText(hit.State));
                    item.Tag = hit;
                    item.UseItemStyleForSubItems = true;
                    item.ForeColor = hit.State == WpsState.Installed ? Installed
                        : hit.State == WpsState.Leftovers ? Leftover
                        : hit.State == WpsState.NoAccess ? NoAccess
                        : Muted;
                    if (hit.HasWps) item.Font = _bold;
                    _list.Items.Add(item);
                    if (keep != null && hit.Sid.Equals(keep, StringComparison.OrdinalIgnoreCase)) pick = item;
                    else if (keep == null && hit.IsCurrent) pick = item;
                }
                if (pick == null && _list.Items.Count > 0) pick = _list.Items[0];
                _list.EndUpdate();
                _selected = null;
                if (pick != null)
                {
                    pick.Selected = true;
                    pick.Focused = true;
                    pick.EnsureVisible();
                    _selected = pick.Tag as ProfileHit;
                }
                FitColumns();
            }
            finally { _binding = false; }
        }

        void FitColumns()
        {
            if (_list.Columns.Count < 2) return;
            _list.Columns[1].Width = 124;
            _list.Columns[0].Width = Math.Max(160, _list.ClientSize.Width - 114);
        }

        void ShowDetails()
        {
            if (_selected == null)
            {
                _details.Text = L.T("details.empty");
                return;
            }
            string nl = Environment.NewLine;
            var sb = new StringBuilder();
            sb.Append(L.T("lbl.account")).Append(":  ").Append(_selected.Account).Append(nl);
            sb.Append(L.T("lbl.state")).Append(":  ").Append(StateText(_selected.State)).Append(nl);
            sb.Append(L.T("lbl.profile")).Append(":  ").Append(_selected.ProfilePath).Append(nl);
            foreach (string trace in _selected.Findings)
                sb.Append(string.Format(L.T("det.trace"), trace)).Append(nl);
            sb.Append(nl);

            if (_selected.State == WpsState.NoAccess)
                sb.Append(L.T("det.noAccess")).Append(nl);
            else if (_selected.HasWps)
            {
                sb.Append(L.T("det.willDelete")).Append(nl);
                foreach (string dir in _selected.Folders) sb.Append(string.Format(L.T("det.folder"), dir)).Append(nl);
                sb.Append(L.T("det.registry")).Append(nl);
                sb.Append(L.T("det.shortcuts")).Append(nl);
                sb.Append(L.T("det.processes")).Append(nl);
            }
            else sb.Append(L.T("det.nothing")).Append(nl);

            sb.Append(nl).Append(L.T("det.machineHead")).Append(nl);
            if (_machineFolders.Count == 0) sb.Append(L.T("det.machineNone")).Append(nl);
            foreach (string dir in _machineFolders) sb.Append(string.Format(L.T("det.folder"), dir)).Append(nl);
            sb.Append(L.T("det.machineItems")).Append(nl);

            sb.Append(nl).Append(L.T("det.keep"));
            _details.Text = sb.ToString();
        }

        void UpdateButtons()
        {
            bool canSelected = _selected != null && _selected.State != WpsState.NoAccess && (_selected.HasWps || _machine.Checked);
            _remove.Enabled = !_busy && canSelected;
            _removeAll.Enabled = !_busy && _hits.Any(h => h.HasWps);
            _rescan.Enabled = !_busy;
            _elevate.Enabled = !_busy && !Admin.IsAdmin;
            _unblock.Enabled = !_busy;
            _machine.Enabled = !_busy;
            _block.Enabled = !_busy;
            _backup.Enabled = !_busy;
            _list.Enabled = !_busy;
            _ru.Enabled = _en.Enabled = !_busy;
        }

        void Elevate()
        {
            if (_busy || Admin.IsAdmin) return;
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = Environment.ProcessPath ?? Application.ExecutablePath,
                    UseShellExecute = true,
                    Verb = "runas"
                });
                Close();
            }
            catch (Win32Exception wex) when (wex.NativeErrorCode == 1223) { }
            catch (Exception ex)
            {
                Logger.Error("elevate-ui", ex);
                MessageBox.Show(this, L.T("elevate.fail"), L.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ------------------------------------------------------------------ actions

        async Task RemoveSelectedAsync()
        {
            if (_busy || _selected == null) return;
            var targets = _selected.HasWps ? new List<ProfileHit> { _selected } : new List<ProfileHit>();
            if (targets.Count == 0 && !_machine.Checked) return;
            string head = targets.Count > 0
                ? string.Format(L.T("confirm.one"), _selected.Account)
                : string.Format(L.T("confirm.machineOnly"), _selected.Account);
            await ConfirmAndRunAsync(targets, head);
        }

        async Task RemoveAllAsync()
        {
            if (_busy) return;
            List<ProfileHit> targets = _hits.Where(h => h.HasWps).ToList();
            if (targets.Count == 0) return;
            string list = string.Join(Environment.NewLine, targets.Select(t => "  •  " + t.Account));
            await ConfirmAndRunAsync(targets, string.Format(L.T("confirm.all"), targets.Count, list));
        }

        async Task ConfirmAndRunAsync(List<ProfileHit> targets, string head)
        {
            var job = new RemovalJob
            {
                Sids = targets.Select(t => t.Sid).ToList(),
                Machine = _machine.Checked,
                Block = _block.Checked,
                Backup = _backup.Checked,
                Russian = L.Russian
            };

            string nl = Environment.NewLine;
            var text = new StringBuilder(head).Append(nl);
            if (targets.Count > 0) text.Append(nl).Append(L.T("confirm.close")).Append(nl);
            if (job.Machine)
            {
                text.Append(nl).Append(L.T("confirm.machine")).Append(nl);
                List<ProfileHit> others = _hits.Where(h => h.State == WpsState.Installed && !job.Sids.Contains(h.Sid)).ToList();
                if (others.Count > 0)
                    text.Append(nl).Append(string.Format(L.T("confirm.others"), others.Count, string.Join(", ", others.Select(o => o.Account)))).Append(nl);
            }
            if (job.Block) text.Append(nl).Append(L.T("confirm.block")).Append(nl);
            if (job.Backup) text.Append(nl).Append(L.T("confirm.backup")).Append(nl);
            text.Append(nl).Append(L.T("confirm.keep"));
            if (NeedsElevation(job)) text.Append(nl).Append(L.T("confirm.uac"));

            bool risky = job.Machine && _hits.Any(h => h.State == WpsState.Installed && !job.Sids.Contains(h.Sid));
            if (MessageBox.Show(this, text.ToString(), L.T("confirm.title"), MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, risky ? MessageBoxDefaultButton.Button2 : MessageBoxDefaultButton.Button1) != DialogResult.Yes)
                return;

            int rc = await RunAsync(job);
            while (rc == 3 && AskAgainAfterAntivirus())
                rc = await RunAsync(job);
            if (rc != 3) ShowResult(rc, false);
        }

        bool AskAgainAfterAntivirus()
        {
            return MessageBox.Show(this, L.T("ask.antivirus"), L.T("app.title"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        async Task UnblockAsync()
        {
            if (_busy) return;
            string text = L.T("confirm.unblock");
            if (!Admin.IsAdmin) text += Environment.NewLine + Environment.NewLine + L.T("confirm.uac");
            if (MessageBox.Show(this, text, L.T("confirm.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var job = new RemovalJob
            {
                Unblock = true,
                Russian = L.Russian,
                Sids = _selected == null ? new List<string>() : new List<string> { _selected.Sid }
            };
            int rc = await RunAsync(job);
            while (rc == 3 && AskAgainAfterAntivirus())
                rc = await RunAsync(job);
            if (rc != 3) ShowResult(rc, true);
        }

        static bool NeedsElevation(RemovalJob job)
        {
            if (Admin.IsAdmin) return false;
            return job.Machine || job.Block || job.Unblock
                   || job.Sids.Any(s => !s.Equals(Admin.CurrentSid, StringComparison.OrdinalIgnoreCase));
        }

        async Task<int> RunAsync(RemovalJob job)
        {
            job.LogId = Guid.NewGuid().ToString("N");
            _log.Clear();
            _tailPos = 0;
            SetBusy(true);
            int rc;
            try
            {
                if (NeedsElevation(job))
                {
                    JobLog.Path = null;
                    _tailPath = JobLog.ElevatedPath(job.LogId);
                    _lastLog = _tailPath;
                    AppendUi(L.T("log.uac"));
                    _timer.Start();
                    rc = await Task.Run(() => Removal.LaunchElevated(job));
                }
                else
                {
                    string path = JobLog.LocalPath(job.LogId);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, "", new UTF8Encoding(false));
                    JobLog.Path = path;
                    _tailPath = path;
                    _lastLog = path;
                    _timer.Start();
                    JobLog.Write(L.T("log.start"));
                    rc = await Task.Run(() => Removal.Execute(job));
                }
            }
            catch (Exception ex)
            {
                Logger.Error("run", ex);
                AppendUi(ex.Message);
                rc = 2;
            }
            finally
            {
                _timer.Stop();
                DrainTail();
                JobLog.Path = null;
                SetBusy(false);
            }
            if (!IsDisposed) Scan();
            return rc;
        }

        void ShowResult(int rc, bool unblock)
        {
            if (IsDisposed) return;
            string text;
            MessageBoxIcon icon = MessageBoxIcon.Warning;
            if (rc == -2) text = L.T("needAdmin");
            else if (rc == -1) text = L.T("result.startFail");
            else if (rc == 0)
            {
                text = unblock ? L.T("result.unblocked") : L.T("result.ok");
                icon = MessageBoxIcon.Information;
            }
            else if (rc == 1) text = L.T("result.warn");
            else text = L.T("result.fail");
            MessageBox.Show(this, text, L.T("app.title"), MessageBoxButtons.OK, icon);
        }

        void SetBusy(bool busy)
        {
            _busy = busy;
            UseWaitCursor = busy;
            UpdateButtons();
        }

        void OpenLog()
        {
            try
            {
                if (!string.IsNullOrEmpty(_lastLog) && File.Exists(_lastLog))
                    Process.Start(new ProcessStartInfo("notepad.exe", "\"" + _lastLog + "\"") { UseShellExecute = true });
                else
                    Logger.OpenFolder();
            }
            catch (Exception ex) { Logger.Warn("open log: " + ex.Message); }
        }

        void AppendUi(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _log.AppendText(line + Environment.NewLine);
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }

        void DrainTail()
        {
            if (string.IsNullOrEmpty(_tailPath) || !File.Exists(_tailPath)) return;
            try
            {
                using (var stream = new FileStream(_tailPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (_tailPos > stream.Length) _tailPos = 0;
                    int count = (int)(stream.Length - _tailPos);
                    if (count <= 0) return;
                    stream.Seek(_tailPos, SeekOrigin.Begin);
                    byte[] buf = new byte[count];
                    int read = stream.Read(buf, 0, count);
                    // Keep a partial UTF-8 line for the next tick.
                    int end = Array.LastIndexOf(buf, (byte)'\n', read - 1);
                    if (end < 0) return;
                    _tailPos += end + 1;
                    _log.AppendText(Encoding.UTF8.GetString(buf, 0, end + 1));
                    _log.SelectionStart = _log.TextLength;
                    _log.ScrollToCaret();
                }
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                L.Changed -= ApplyLanguage;
                _timer?.Dispose();
                _bold?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
