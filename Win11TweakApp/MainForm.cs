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
        const string Hint = "Point at a tweak to see what it does.";

        static readonly Color Bg = Color.FromArgb(19, 19, 21);
        static readonly Color Surface = Color.FromArgb(28, 28, 31);
        static readonly Color CardBg = Color.FromArgb(34, 34, 38);
        static readonly Color CardHover = Color.FromArgb(44, 44, 50);
        static readonly Color Border = Color.FromArgb(60, 60, 66);
        static readonly Color Fg = Color.FromArgb(236, 236, 240);
        static readonly Color Muted = Color.FromArgb(150, 150, 160);
        static readonly Color Off = Color.FromArgb(110, 110, 120);
        static readonly Color Accent = Color.FromArgb(76, 160, 255);
        static readonly Color ButtonBlue = Color.FromArgb(0, 103, 192);
        static readonly Color Warn = Color.FromArgb(255, 185, 60);

        enum ButtonKind { Primary, Secondary, Ghost }

        class Row
        {
            public Tweak Tweak;
            public string Missing;
            public Control Item;
            public string SearchText;
            public bool Shown = true;

            public bool Available => Missing == null;
            public int Kind => !Available ? 2 : Tweak.Default ? 0 : 1;

            public bool Checked
            {
                get => Item is CheckBox check && check.Checked;
                set { if (Item is CheckBox check) check.Checked = value; }
            }
        }

        class Card
        {
            public Panel Panel;
            public Label Count;
            public Label[] Captions;
            public List<Row> Rows;
        }

        class BufferedPanel : Panel
        {
            public BufferedPanel() { DoubleBuffered = true; }
        }

        readonly Font fontTitle = new Font("Segoe UI Semibold", 16);
        readonly Font fontItem = new Font("Segoe UI Semibold", 10);
        readonly Font fontRow = new Font("Segoe UI", 9.5f);
        readonly Font fontDesc = new Font("Segoe UI", 9);
        readonly Font fontGroup = new Font("Segoe UI Semibold", 9);

        readonly Engine engine = new Engine(Engine.DefaultBackupRoot());
        readonly List<Row> rows = new List<Row>();
        readonly List<Card> cards = new List<Card>();
        readonly float scale;

        Panel list;
        TextBox logBox, search;
        Label selected, info;
        Button apply, quick, restore;
        bool busy;

        public MainForm(Hardware hardware)
        {
            engine.Hw = hardware;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;

            AutoScaleMode = AutoScaleMode.None;
            Text = AppName;
            ShowIcon = false;
            Font = new Font("Segoe UI", 10);
            BackColor = Bg;
            ForeColor = Fg;
            StartPosition = FormStartPosition.CenterScreen;
            Size work = Screen.PrimaryScreen.WorkingArea.Size;
            Size = new Size(Math.Min(S(1480), work.Width), Math.Min(S(900), work.Height));
            MinimumSize = new Size(Math.Min(S(1000), work.Width), Math.Min(S(640), work.Height));

            SuspendLayout();
            BuildList();
            BuildInfo();
            BuildLog();
            BuildActionBar();
            BuildHeader();
            BuildCards();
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
            var host = new Panel { Dock = DockStyle.Fill, Padding = P(24, 0, 8, 0), BackColor = Bg };
            Controls.Add(host);
            list = new BufferedPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Bg };
            list.Resize += (s, e) => LayoutCards();
            host.Controls.Add(list);
        }

        void BuildInfo()
        {
            info = new Label
            {
                Text = Hint,
                UseMnemonic = false,
                AutoEllipsis = true,
                Dock = DockStyle.Bottom,
                Height = S(40),
                Padding = P(22, 0, 24, 0),
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(info);
        }

        void BuildLog()
        {
            var host = new Panel { Dock = DockStyle.Bottom, Height = S(110), Padding = P(24, 0, 24, 12), BackColor = Bg };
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

        void BuildHeader()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = S(80), BackColor = Bg };
            Controls.Add(header);
            var left = new Panel { Dock = DockStyle.Fill };
            header.Controls.Add(left);
            left.Controls.Add(new Label { Text = AppName, Font = fontTitle, AutoSize = true, Location = new Point(S(20), S(10)) });
            left.Controls.Add(new Label
            {
                Text = engine.Hw.Summary(),
                UseMnemonic = false,
                AutoEllipsis = true,
                Font = fontDesc,
                ForeColor = Muted,
                Location = new Point(S(24), S(44)),
                Size = new Size(left.Width - S(24), S(20)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            });
            var flow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Dock = DockStyle.Right,
                Width = S(630),
                Padding = P(0, 20, 24, 0),
                BackColor = Bg
            };
            header.Controls.Add(flow);
            flow.Controls.Add(NewButton("Uncheck all", ButtonKind.Ghost, 110, 30, () => SetChecks(rows, r => false)));
            flow.Controls.Add(NewButton("Check all", ButtonKind.Ghost, 100, 30, () => SetChecks(rows, r => true)));
            flow.Controls.Add(NewButton("Recommended", ButtonKind.Ghost, 120, 30, () => SetChecks(rows, r => r.Tweak.Default)));
            search = new TextBox
            {
                Width = S(220),
                Margin = P(0, 3, 4, 0),
                BackColor = CardBg,
                ForeColor = Fg,
                BorderStyle = BorderStyle.FixedSingle
            };
            search.TextChanged += (s, e) => FilterRows();
            flow.Controls.Add(search);
        }

        void BuildCards()
        {
            list.SuspendLayout();
            foreach (Tweak tweak in Tweaks.All) rows.Add(NewRow(tweak));
            foreach (var group in rows.GroupBy(r => r.Tweak.Group)) cards.Add(NewCard(group.Key, group.OrderBy(r => r.Kind).ToList()));
            list.Controls.AddRange(cards.Select(c => c.Panel).ToArray());
            list.ResumeLayout();
        }

        Card NewCard(string group, List<Row> items)
        {
            var panel = new BufferedPanel { Width = S(330), BackColor = CardBg };
            var title = new Label
            {
                Text = group,
                UseMnemonic = false,
                Font = fontItem,
                ForeColor = Accent,
                AutoSize = true,
                Location = new Point(S(10), S(9))
            };
            panel.Controls.Add(title);
            var count = new Label
            {
                Font = fontDesc,
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(S(14) + title.PreferredWidth, S(11))
            };
            panel.Controls.Add(count);
            if (items.Any(r => r.Available))
            {
                panel.Controls.Add(NewLink("None", 46, () => SetChecks(items, r => false)));
                panel.Controls.Add(NewLink("All", 76, () => SetChecks(items, r => true)));
            }
            var captions = new[] { null, NewCaption("Optional", Warn), NewCaption("Not for this PC", Muted) };
            panel.Controls.AddRange(captions.Skip(1).ToArray());
            panel.Controls.AddRange(items.Select(r => r.Item).ToArray());
            return new Card { Panel = panel, Count = count, Captions = captions, Rows = items };
        }

        Label NewCaption(string text, Color color) =>
            new Label { Text = text, Font = fontGroup, ForeColor = color, TextAlign = ContentAlignment.BottomLeft };

        LinkLabel NewLink(string text, int fromRight, Action onClick)
        {
            var link = new LinkLabel
            {
                Text = text,
                Font = fontDesc,
                AutoSize = true,
                LinkColor = Muted,
                ActiveLinkColor = Fg,
                LinkBehavior = LinkBehavior.HoverUnderline,
                Location = new Point(S(330 - fromRight), S(11)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            link.LinkClicked += (s, e) => onClick();
            return link;
        }

        Row NewRow(Tweak tweak)
        {
            var row = new Row
            {
                Tweak = tweak,
                Missing = engine.Hw.Missing(tweak.Needs),
                SearchText = (tweak.Group + " " + tweak.Text + " " + tweak.Desc).ToLowerInvariant()
            };
            if (row.Available)
            {
                var check = new CheckBox
                {
                    Text = tweak.Text,
                    UseMnemonic = false,
                    AutoEllipsis = true,
                    Checked = tweak.Default,
                    Cursor = Cursors.Hand
                };
                check.CheckedChanged += (s, e) => UpdateCounts();
                row.Item = check;
            }
            else
            {
                row.Item = new Label
                {
                    Text = tweak.Text,
                    UseMnemonic = false,
                    AutoEllipsis = true,
                    ForeColor = Off,
                    Padding = P(15, 0, 0, 0),
                    TextAlign = ContentAlignment.MiddleLeft
                };
            }
            row.Item.Font = fontRow;
            row.Item.BackColor = CardBg;
            row.Item.Enter += (s, e) => ShowInfo(row);
            row.Item.MouseEnter += (s, e) => { row.Item.BackColor = CardHover; ShowInfo(row); };
            row.Item.MouseLeave += (s, e) => row.Item.BackColor = CardBg;
            return row;
        }

        void ShowInfo(Row row)
        {
            info.Text = row.Tweak.Text + (row.Available ? ": " : " (" + row.Missing + "): ") + row.Tweak.Desc;
        }

        void LayoutCards()
        {
            int gap = S(12);
            int width = list.Width - SystemInformation.VerticalScrollBarWidth - S(8);
            if (width < S(200)) return;
            int columns = Math.Max(1, (width + gap) / (S(330) + gap));
            int cardWidth = (width - gap * (columns - 1)) / columns;

            list.SuspendLayout();
            List<Card> shown = cards.Where(c => c.Rows.Any(r => r.Shown)).ToList();
            foreach (Card c in cards) c.Panel.Visible = shown.Contains(c);
            int[] heights = shown.Select(c => ArrangeCard(c, cardWidth)).ToArray();
            int limit = heights.DefaultIfEmpty(0).Max();
            int[] place = Split(heights, limit, gap);
            while (place.DefaultIfEmpty(0).Max() >= columns)
            {
                limit += S(8);
                place = Split(heights, limit, gap);
            }

            Point scroll = list.AutoScrollPosition;
            int top = 0;
            for (int i = 0; i < shown.Count; i++)
            {
                if (i > 0 && place[i] != place[i - 1]) top = 0;
                shown[i].Panel.SetBounds(scroll.X + place[i] * (cardWidth + gap), scroll.Y + top, cardWidth, heights[i]);
                top += heights[i] + gap;
            }
            list.ResumeLayout();
            if (list.HorizontalScroll.Visible) list.PerformLayout();
        }

        static int[] Split(int[] heights, int limit, int gap)
        {
            var place = new int[heights.Length];
            int column = 0, used = 0;
            for (int i = 0; i < heights.Length; i++)
            {
                if (used > 0 && used + heights[i] > limit)
                {
                    column++;
                    used = 0;
                }
                place[i] = column;
                used += heights[i] + gap;
            }
            return place;
        }

        int ArrangeCard(Card card, int width)
        {
            int inner = width - S(20), top = S(34);
            for (int kind = 0; kind < card.Captions.Length; kind++)
            {
                List<Row> items = card.Rows.Where(r => r.Kind == kind && r.Shown).ToList();
                Label caption = card.Captions[kind];
                if (caption != null)
                {
                    caption.Visible = items.Count > 0;
                    caption.SetBounds(S(10), top, inner, S(22));
                    if (items.Count > 0) top += S(24);
                }
                foreach (Row r in items)
                {
                    r.Item.SetBounds(S(12), top, inner, S(24));
                    top += S(24);
                }
            }
            foreach (Row r in card.Rows) r.Item.Visible = r.Shown;
            return top + S(8);
        }

        void FilterRows()
        {
            string query = search.Text.Trim().ToLowerInvariant();
            foreach (Row r in rows) r.Shown = r.SearchText.Contains(query);
            list.AutoScrollPosition = Point.Empty;
            LayoutCards();
            info.Text = rows.Any(r => r.Shown) ? Hint : "No tweaks found.";
        }

        void SetChecks(IEnumerable<Row> items, Func<Row, bool> state)
        {
            foreach (Row r in items.Where(r => r.Shown && r.Available)) r.Checked = state(r);
        }

        void UpdateCounts()
        {
            int count = rows.Count(r => r.Checked);
            selected.Text = count + " of " + rows.Count(r => r.Available) + " tweaks selected";
            apply.Enabled = quick.Enabled = count > 0 && !busy;
            restore.Enabled = !busy;
            foreach (Card c in cards)
            {
                int usable = c.Rows.Count(r => r.Available);
                c.Count.Text = usable == 0 ? "" : c.Rows.Count(r => r.Checked) + " / " + usable;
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
            List<Tweak> chosen = rows.Where(r => r.Checked).Select(r => r.Tweak).ToList();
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
            engine.Log("   ! " + Messages.Describe(ex));
            MessageBox.Show(this, "Something went wrong:\n\n" + Messages.Describe(ex), AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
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
            LayoutCards();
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
