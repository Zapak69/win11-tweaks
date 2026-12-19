using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Win11Tweak
{
    public class MainForm : Form
    {
        const string AppName = "Win11 Tweak";

        static readonly Color Bg = Color.FromArgb(19, 19, 21);
        static readonly Color Surface = Color.FromArgb(28, 28, 31);
        static readonly Color Card = Color.FromArgb(34, 34, 38);
        static readonly Color CardHover = Color.FromArgb(44, 44, 50);
        static readonly Color CardOn = Color.FromArgb(30, 42, 58);
        static readonly Color Border = Color.FromArgb(60, 60, 66);
        static readonly Color Fg = Color.FromArgb(236, 236, 240);
        static readonly Color Muted = Color.FromArgb(150, 150, 160);
        static readonly Color Accent = Color.FromArgb(76, 160, 255);
        static readonly Color ButtonBlue = Color.FromArgb(0, 103, 192);
        static readonly Color Warn = Color.FromArgb(255, 185, 60);

        enum ButtonKind { Primary, Secondary, Ghost }

        class Row
        {
            public Tweak Tweak;
            public Panel Panel;
            public CheckBox Check;
            public string SearchText;
            public bool Shown = true;
        }

        class GroupHeader
        {
            public Panel Panel;
            public Label Count;
        }

        class BufferedPanel : Panel
        {
            public BufferedPanel() { DoubleBuffered = true; }
        }

        class BufferedFlow : FlowLayoutPanel
        {
            public BufferedFlow() { DoubleBuffered = true; }
        }

        readonly Font fontTitle = new Font("Segoe UI Semibold", 20);
        readonly Font fontItem = new Font("Segoe UI Semibold", 10);
        readonly Font fontDesc = new Font("Segoe UI", 9);
        readonly Font fontGroup = new Font("Segoe UI Semibold", 9);
        readonly Font fontBadge = new Font("Segoe UI Semibold", 7.5f);

        readonly Engine engine = new Engine(Engine.DefaultBackupRoot());
        readonly List<Row> rows = new List<Row>();
        readonly Dictionary<string, GroupHeader> headers = new Dictionary<string, GroupHeader>();
        readonly float scale;

        FlowLayoutPanel list;
        TextBox logBox, search;
        Label selected;
        Button apply, quick, restore;
        bool busy;

        public MainForm()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;

            AutoScaleMode = AutoScaleMode.None;
            Text = AppName;
            Icon = Icon.ExtractAssociatedIcon(typeof(MainForm).Assembly.Location);
            Font = new Font("Segoe UI", 10);
            BackColor = Bg;
            ForeColor = Fg;
            StartPosition = FormStartPosition.CenterScreen;
            Size work = Screen.PrimaryScreen.WorkingArea.Size;
            Size = new Size(Math.Min(S(1000), work.Width), Math.Min(S(860), work.Height));
            MinimumSize = new Size(Math.Min(S(900), work.Width), Math.Min(S(640), work.Height));

            SuspendLayout();
            BuildList();
            BuildLog();
            BuildActionBar();
            BuildToolbar();
            BuildHeader();
            BuildRows();
            ResumeLayout();

            engine.Output = AppendLog;
            UpdateCounts();
        }

        int S(int value) => (int)Math.Round(value * scale);

        Padding P(int left, int top, int right, int bottom) => new Padding(S(left), S(top), S(right), S(bottom));

        Button NewButton(string text, ButtonKind kind, int width, int height, Action onClick)
        {
            var b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(S(width), S(height)),
                Margin = P(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                ForeColor = Color.White
            };
            switch (kind)
            {
                case ButtonKind.Primary:
                    b.BackColor = ButtonBlue;
                    b.Font = fontItem;
                    b.FlatAppearance.BorderSize = 0;
                    break;
                case ButtonKind.Ghost:
                    b.BackColor = Bg;
                    b.ForeColor = Fg;
                    b.FlatAppearance.BorderColor = Border;
                    b.FlatAppearance.BorderSize = 1;
                    break;
                default:
                    b.BackColor = Color.FromArgb(52, 52, 58);
                    b.FlatAppearance.BorderSize = 0;
                    break;
            }
            b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(b.BackColor, 0.25f);
            b.Click += (s, e) => onClick();
            return b;
        }

        void BuildList()
        {
            var host = new Panel { Dock = DockStyle.Fill, Padding = P(24, 0, 12, 8), BackColor = Bg };
            Controls.Add(host);
            list = new BufferedFlow
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = Bg
            };
            list.Resize += (s, e) => ResizeRows();
            host.Controls.Add(list);
        }

        void BuildLog()
        {
            var host = new Panel { Dock = DockStyle.Bottom, Height = S(150), Padding = P(24, 0, 24, 12), BackColor = Bg };
            Controls.Add(host);
            var font = new Font("Cascadia Mono", 9);
            if (font.Name != "Cascadia Mono") font = new Font("Consolas", 9);
            logBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(12, 12, 14),
                ForeColor = Color.FromArgb(170, 215, 175),
                BorderStyle = BorderStyle.None,
                Font = font,
                Dock = DockStyle.Fill
            };
            host.Controls.Add(logBox);
            host.Controls.Add(new Label
            {
                Text = "ACTIVITY LOG",
                Font = fontGroup,
                ForeColor = Muted,
                Dock = DockStyle.Top,
                Height = S(24)
            });
        }

        void BuildActionBar()
        {
            var bar = new Panel { Dock = DockStyle.Bottom, Height = S(64), BackColor = Surface };
            Controls.Add(bar);
            selected = new Label { AutoSize = true, Font = fontItem, ForeColor = Fg, Location = new Point(S(24), S(22)) };
            bar.Controls.Add(selected);
            var flow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Dock = DockStyle.Right,
                Width = S(640),
                Padding = P(0, 15, 24, 0),
                BackColor = Surface
            };
            bar.Controls.Add(flow);
            apply = NewButton("Backup && apply", ButtonKind.Primary, 150, 34, () => RunTweaks(true));
            quick = NewButton("Apply without backup", ButtonKind.Secondary, 170, 34, () => RunTweaks(false));
            restore = NewButton("Restore...", ButtonKind.Ghost, 110, 34, RunRestore);
            Button folder = NewButton("Backups", ButtonKind.Ghost, 90, 34, OpenBackups);
            flow.Controls.AddRange(new Control[] { apply, quick, restore, folder });
        }

        void BuildToolbar()
        {
            var bar = new Panel { Dock = DockStyle.Top, Height = S(52), BackColor = Bg };
            Controls.Add(bar);
            search = new TextBox
            {
                Location = new Point(S(24), S(12)),
                Width = S(240),
                BackColor = Card,
                ForeColor = Fg,
                BorderStyle = BorderStyle.FixedSingle
            };
            search.TextChanged += (s, e) => FilterRows();
            bar.Controls.Add(search);
            var flow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Dock = DockStyle.Right,
                Width = S(580),
                Padding = P(0, 10, 24, 0),
                BackColor = Bg
            };
            bar.Controls.Add(flow);
            flow.Controls.Add(NewButton("Uncheck all", ButtonKind.Ghost, 110, 30, () => SetChecks(r => r.Shown, false)));
            flow.Controls.Add(NewButton("Check all", ButtonKind.Ghost, 100, 30, () => SetChecks(r => r.Shown, true)));
            flow.Controls.Add(NewButton("Recommended", ButtonKind.Ghost, 120, 30, () =>
            {
                foreach (Row r in rows) r.Check.Checked = r.Tweak.Default;
            }));
        }

        void BuildHeader()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = S(86), BackColor = Bg };
            Controls.Add(header);
            header.Controls.Add(new Label { Text = AppName, Font = fontTitle, AutoSize = true, Location = new Point(S(20), S(12)) });
            header.Controls.Add(new Label
            {
                Text = "Clean, fast and minimal Windows 11. Every change is journaled and can be reverted with Restore.",
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(S(24), S(54))
            });
        }

        void BuildRows()
        {
            list.SuspendLayout();
            foreach (Tweak tweak in Tweaks.All)
            {
                if (!headers.ContainsKey(tweak.Group)) AddGroupHeader(tweak.Group);
                AddRow(tweak);
            }
            list.ResumeLayout();
        }

        void AddGroupHeader(string group)
        {
            var panel = new BufferedPanel { Width = S(800), Height = S(40), Margin = P(0, 6, 0, 0), BackColor = Bg };
            var title = new Label
            {
                Text = group.ToUpperInvariant(),
                UseMnemonic = false,
                Font = fontGroup,
                ForeColor = Accent,
                AutoSize = true,
                Location = new Point(S(2), S(16))
            };
            panel.Controls.Add(title);
            var count = new Label
            {
                Font = fontDesc,
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(title.PreferredWidth + S(12), S(16))
            };
            panel.Controls.Add(count);
            AddGroupLink(panel, "None", 52, group, false);
            AddGroupLink(panel, "All", 92, group, true);
            list.Controls.Add(panel);
            headers[group] = new GroupHeader { Panel = panel, Count = count };
        }

        void AddGroupLink(Panel panel, string text, int fromRight, string group, bool state)
        {
            var link = new LinkLabel
            {
                Text = text,
                Font = fontDesc,
                AutoSize = true,
                LinkColor = Accent,
                ActiveLinkColor = Fg,
                LinkBehavior = LinkBehavior.HoverUnderline,
                Location = new Point(panel.Width - S(fromRight), S(16)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            link.LinkClicked += (s, e) => SetChecks(r => r.Shown && r.Tweak.Group == group, state);
            panel.Controls.Add(link);
        }

        void AddRow(Tweak tweak)
        {
            var panel = new BufferedPanel
            {
                Width = S(800),
                Height = S(58),
                Margin = P(0, 0, 0, 6),
                BackColor = Card,
                Cursor = Cursors.Hand
            };
            var check = new CheckBox
            {
                Text = tweak.Text,
                UseMnemonic = false,
                Font = fontItem,
                ForeColor = Fg,
                AutoSize = true,
                Location = new Point(S(14), S(8)),
                Checked = tweak.Default
            };
            var row = new Row
            {
                Tweak = tweak,
                Panel = panel,
                Check = check,
                SearchText = (tweak.Group + " " + tweak.Text + " " + tweak.Desc).ToLowerInvariant()
            };
            var clickable = new List<Control>
            {
                panel,
                new Label
                {
                    Text = tweak.Desc,
                    UseMnemonic = false,
                    Font = fontDesc,
                    ForeColor = Muted,
                    AutoSize = true,
                    Location = new Point(S(32), S(32))
                }
            };
            if (!tweak.Default)
            {
                var badge = new Label
                {
                    Text = "OPTIONAL",
                    Font = fontBadge,
                    ForeColor = Warn,
                    AutoSize = true,
                    Anchor = AnchorStyles.Top | AnchorStyles.Right
                };
                badge.Location = new Point(panel.Width - badge.PreferredWidth - S(16), S(11));
                clickable.Add(badge);
            }

            panel.Controls.Add(check);
            foreach (Control c in clickable)
            {
                if (c != panel) panel.Controls.Add(c);
                c.Click += (s, e) => check.Checked = !check.Checked;
            }
            foreach (Control c in clickable.Concat(new[] { check }))
            {
                c.MouseEnter += (s, e) => ColorRow(row);
                c.MouseLeave += (s, e) => ColorRow(row);
            }
            check.CheckedChanged += (s, e) => { ColorRow(row); UpdateCounts(); };

            list.Controls.Add(panel);
            rows.Add(row);
            ColorRow(row);
        }

        static void ColorRow(Row row)
        {
            bool hover = row.Panel.IsHandleCreated &&
                         row.Panel.ClientRectangle.Contains(row.Panel.PointToClient(Cursor.Position));
            row.Panel.BackColor = hover ? CardHover : row.Check.Checked ? CardOn : Card;
        }

        void ResizeRows()
        {
            int width = list.ClientSize.Width - S(14);
            if (width < S(300)) return;
            list.SuspendLayout();
            foreach (Control c in list.Controls) c.Width = width;
            list.ResumeLayout();
        }

        void FilterRows()
        {
            string query = search.Text.Trim().ToLowerInvariant();
            list.SuspendLayout();
            foreach (Row r in rows)
            {
                r.Shown = r.SearchText.Contains(query);
                r.Panel.Visible = r.Shown;
            }
            foreach (var h in headers) h.Value.Panel.Visible = rows.Any(r => r.Shown && r.Tweak.Group == h.Key);
            list.ResumeLayout();
        }

        void SetChecks(Func<Row, bool> filter, bool state)
        {
            foreach (Row r in rows.Where(filter)) r.Check.Checked = state;
        }

        void UpdateCounts()
        {
            int count = rows.Count(r => r.Check.Checked);
            selected.Text = count + " of " + rows.Count + " tweaks selected";
            apply.Enabled = quick.Enabled = count > 0 && !busy;
            restore.Enabled = !busy;
            foreach (var h in headers)
            {
                var group = rows.Where(r => r.Tweak.Group == h.Key).ToList();
                h.Value.Count.Text = group.Count(r => r.Check.Checked) + " / " + group.Count;
            }
        }

        void SetBusy(bool value)
        {
            busy = value;
            UseWaitCursor = value;
            UpdateCounts();
        }

        void AppendLog(string line)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke((Action)(() => logBox.AppendText(line + "\r\n")));
        }

        DialogResult Ask(string text, MessageBoxIcon icon) =>
            MessageBox.Show(this, text, AppName, MessageBoxButtons.YesNo, icon);

        void OpenBackups()
        {
            Directory.CreateDirectory(engine.BackupRoot);
            Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                "\"" + engine.BackupRoot + "\"");
        }

        async void RunTweaks(bool withBackup)
        {
            List<Tweak> chosen = rows.Where(r => r.Check.Checked).Select(r => r.Tweak).ToList();
            if (chosen.Count == 0) return;
            DialogResult answer = withBackup
                ? Ask("A backup will be created and " + chosen.Count + " tweaks applied.\n\nContinue?", MessageBoxIcon.Question)
                : Ask(chosen.Count + " tweaks will be applied WITHOUT a restore point or registry export.\n" +
                      "Only the change journal is saved, so settings can still be reverted with Restore (removed apps cannot).\n\nContinue?",
                      MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) return;

            SetBusy(true);
            try
            {
                if (withBackup)
                {
                    bool ok = await Task.Run(() => engine.NewBackup());
                    if (!ok && Ask("The system restore point could not be created.\n" +
                                   "The registry export and change journal were saved, so Restore will still work.\n\nContinue?",
                                   MessageBoxIcon.Warning) != DialogResult.Yes)
                    {
                        engine.Log("Cancelled.");
                        return;
                    }
                }
                else
                {
                    await Task.Run(() => engine.NewSession());
                }
                await Task.Run(() => engine.Apply(chosen));
                MessageBox.Show(this, "Done! Restart your PC for all changes to take effect.\n\nChange journal: " + engine.Session, AppName);
            }
            catch (Exception ex)
            {
                ShowFailure(ex);
            }
            finally
            {
                SetBusy(false);
            }
        }

        async void RunRestore()
        {
            string file;
            using (var dialog = new OpenFileDialog
            {
                Title = "Select changes.json from a backup folder",
                Filter = "Change journal (changes.json)|changes.json"
            })
            {
                if (Directory.Exists(engine.BackupRoot)) dialog.InitialDirectory = engine.BackupRoot;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                file = dialog.FileName;
            }

            SetBusy(true);
            try
            {
                await Task.Run(() =>
                {
                    engine.Restore(file);
                    engine.RestartExplorer();
                });
                MessageBox.Show(this, "Restore complete. Please restart your PC.", AppName);
            }
            catch (Exception ex)
            {
                ShowFailure(ex);
            }
            finally
            {
                SetBusy(false);
            }
        }

        void ShowFailure(Exception ex)
        {
            engine.Log("   ! " + ex.Message);
            MessageBox.Show(this, "Something went wrong:\n\n" + ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SendMessage(search.Handle, 0x1501, (IntPtr)1, "Search tweaks...");
            SetWindowTheme(list.Handle, "DarkMode_Explorer", null);
            SetWindowTheme(logBox.Handle, "DarkMode_Explorer", null);
            ResizeRows();
            list.Focus();
            engine.Log("Ready. Pick your tweaks and click \"Backup & apply\".");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                MessageBox.Show(this, "Tweaks are still being applied. Please wait until they finish.", AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            base.OnFormClosing(e);
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, string lParam);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);
    }
}
