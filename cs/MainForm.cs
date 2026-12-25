using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NcmTool
{
    public class FileEntry
    {
        public string Path;
        public string Root;
        public ListViewItem Item;
    }

    public class MainForm : Form
    {
        static readonly Color Bg = Ui.Bg;
        static readonly Color Accent = Ui.Accent;
        static readonly Color Ink = Ui.Ink;
        static readonly Color Sub = Ui.Sub;
        static readonly Color Line = Ui.Line;
        static readonly Color Green = Color.FromArgb(28, 158, 91);
        static readonly Color Red = Color.FromArgb(204, 44, 44);
        static readonly Color Amber = Color.FromArgb(178, 107, 0);

        readonly Font uiFont = new Font("Microsoft YaHei UI", 9F);
        readonly Font subFont = new Font("Microsoft YaHei UI", 8.5F);

        ListView list;
        SlimBar bar;
        Label lblCount, lblProgress, lblHint;
        TextBox log;
        Button btnStart, btnStop, btnAddFolder, btnAddFile, btnRemove, btnClear, btnOpenOut, btnBrowse;
        RadioButton rbSame, rbCustom;
        TextBox txtOut;
        CheckBox chkTree, chkCover, chkDelete;
        ComboBox cboMode, cboName, cboConflict;

        readonly List<FileEntry> files = new List<FileEntry>();
        volatile bool running = false;
        volatile bool stopFlag = false;

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hWnd, string subAppName, string subIdList);

        public MainForm(string[] args)
        {
            Text = "NC2P3 · NCM 转 MP3 工具";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }
            ClientSize = new Size(1020, 780);
            MinimumSize = new Size(940, 700);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Bg;
            Font = uiFont;
            AllowDrop = true;

            BuildUi();
            if (args != null && args.Length > 0)
            {
                var items = new List<KeyValuePair<string, string>>();
                foreach (string raw in args)
                {
                    string a = (raw ?? "").Trim().Trim('"');
                    try
                    {
                        if (Directory.Exists(a)) CollectFolder(a, items);
                        else if (File.Exists(a) && a.ToLower().EndsWith(".ncm"))
                            items.Add(new KeyValuePair<string, string>(a, Path.GetDirectoryName(a)));
                    }
                    catch { }
                }
                if (items.Count > 0) AddItems(items);
            }
        }

        // ------------------------------------------------------------------ UI
        void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 7,
                Padding = new Padding(22, 16, 22, 12),
                BackColor = Bg
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 178));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));

            // ---- 标题
            var head = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            var lblTitle = new Label
            {
                Text = "NC2P3 · NCM 转 MP3",
                Font = new Font("Microsoft YaHei UI", 19F, FontStyle.Bold),
                ForeColor = Ink,
                AutoSize = true,
                Location = new Point(0, 0)
            };
            lblHint = new Label
            {
                Text = "批量解密 .ncm 文件，直接导出为 MP3（不重新编码，音质无损）",
                ForeColor = Sub,
                AutoSize = true,
                Font = subFont,
                Location = new Point(3, 40)
            };
            lblCount = new Label
            {
                Text = "未添加文件",
                ForeColor = Sub,
                AutoSize = false,
                TextAlign = ContentAlignment.BottomRight,
                Dock = DockStyle.Right,
                Width = 200,
                Font = subFont,
                Padding = new Padding(0, 0, 2, 13)
            };
            head.Controls.Add(lblTitle);
            head.Controls.Add(lblHint);
            head.Controls.Add(lblCount);
            root.Controls.Add(head, 0, 0);

            // ---- 工具栏
            var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(0, 2, 0, 8) };
            btnAddFolder = MakeButton("添加文件夹", 112, false);
            btnAddFile = MakeButton("添加文件", 98, false);
            btnRemove = MakeButton("移除选中", 98, false);
            btnClear = MakeButton("清空列表", 98, false);
            btnOpenOut = MakeButton("打开输出目录", 124, false);
            btnAddFolder.Click += delegate { AddFolder(); };
            btnAddFile.Click += delegate { AddFiles(); };
            btnRemove.Click += delegate { RemoveSelected(); };
            btnClear.Click += delegate { ClearList(); };
            btnOpenOut.Click += delegate { OpenOutput(); };
            tools.Controls.Add(btnAddFolder);
            tools.Controls.Add(btnAddFile);
            tools.Controls.Add(btnRemove);
            tools.Controls.Add(btnClear);
            tools.Controls.Add(btnOpenOut);
            root.Controls.Add(tools, 0, 1);

            // ---- 列表卡片
            var cardList = new CardPanel { Dock = DockStyle.Fill, Radius = 12, Padding = new Padding(1) };
            list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                GridLines = false,
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 9F),
                MultiSelect = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            var il = new ImageList();
            il.ImageSize = new Size(1, 28);
            il.ColorDepth = ColorDepth.Depth32Bit;
            list.SmallImageList = il;
            list.Columns.Add("状态", 78, HorizontalAlignment.Center);
            list.Columns.Add("文件名", 380, HorizontalAlignment.Left);
            list.Columns.Add("大小", 86, HorizontalAlignment.Right);
            list.Columns.Add("输出文件名", 300, HorizontalAlignment.Left);
            list.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Delete) RemoveSelected(); };
            list.Resize += delegate { FitNameColumn(); };
            // 自绘表头与行，去掉系统风格的竖线与凸起
            var headerFont = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
            list.OwnerDraw = true;
            list.DrawColumnHeader += delegate (object s, DrawListViewColumnHeaderEventArgs e)
            {
                e.Graphics.FillRectangle(Brushes.White, e.Bounds);
                using (var p = new Pen(Ui.Line))
                    e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                var fmt = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
                if (e.Header.TextAlign == HorizontalAlignment.Right) fmt |= TextFormatFlags.Right;
                else if (e.Header.TextAlign == HorizontalAlignment.Center) fmt |= TextFormatFlags.HorizontalCenter;
                var r = new Rectangle(e.Bounds.X + 10, e.Bounds.Y - 1, e.Bounds.Width - 18, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, headerFont, r,
                    Color.FromArgb(112, 112, 118), fmt);
            };
            list.DrawItem += delegate (object s, DrawListViewItemEventArgs e)
            {
                Color bg = e.Item.Selected ? Color.FromArgb(232, 242, 255) : Color.White;
                using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);
            };
            list.DrawSubItem += delegate (object s, DrawListViewSubItemEventArgs e)
            {
                Color bg = e.Item.Selected ? Color.FromArgb(232, 242, 255) : Color.White;
                using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);
                var fmt = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
                if (e.ColumnIndex == 0) fmt |= TextFormatFlags.HorizontalCenter;
                else if (e.ColumnIndex == 2) fmt |= TextFormatFlags.Right;
                var r = new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 18, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, list.Font, r, e.Item.ForeColor, fmt);
            };
            cardList.Controls.Add(list);
            cardList.Resize += delegate { Ui.SetRoundRegion(list, 11); };
            root.Controls.Add(cardList, 0, 2);

            // ---- 输出设置卡片
            var cardSet = new CardPanel
            {
                Dock = DockStyle.Fill,
                Radius = 12,
                Padding = new Padding(18, 8, 16, 10),
                Margin = new Padding(0, 10, 0, 0)
            };
            var setWrap = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.White };
            setWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            setWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            setWrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var lblSet = new Label
            {
                Text = "输出设置",
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                ForeColor = Ink,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.White
            };
            setWrap.Controls.Add(lblSet, 0, 0);

            var gl = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 4, BackColor = Color.White };
            gl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
            gl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            gl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            gl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 248));
            for (int i = 0; i < 4; i++) gl.RowStyles.Add(new RowStyle(SizeType.Percent, 25));

            // 第1行：导出位置
            rbSame = new RadioButton { Text = "源文件所在文件夹", Checked = true, AutoSize = true, BackColor = Color.White, ForeColor = Ink, Dock = DockStyle.Fill, Margin = new Padding(0) };
            rbCustom = new RadioButton { Text = "指定文件夹", AutoSize = true, BackColor = Color.White, ForeColor = Ink, Dock = DockStyle.Fill, Margin = new Padding(18, 0, 0, 0) };
            var p1 = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0) };
            p1.Controls.Add(rbSame);
            p1.Controls.Add(rbCustom);
            rbSame.CheckedChanged += delegate { ToggleOutDir(); };
            gl.Controls.Add(MakeLabel("导出位置"), 0, 0);
            gl.SetColumnSpan(p1, 3);
            gl.Controls.Add(p1, 1, 0);

            // 第2行：目录
            gl.Controls.Add(MakeLabel("输出文件夹"), 0, 1);
            txtOut = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White,
                ForeColor = Ink,
                Font = uiFont,
                Margin = new Padding(0, 3, 10, 3)
            };
            gl.Controls.Add(txtOut, 1, 1);
            btnBrowse = MakeButton("浏览…", 72, false);
            btnBrowse.Dock = DockStyle.Fill;
            btnBrowse.Height = 28;
            btnBrowse.Margin = new Padding(0, 2, 12, 2);
            btnBrowse.Font = subFont;
            btnBrowse.Click += delegate { BrowseOut(); };
            gl.Controls.Add(btnBrowse, 2, 1);
            chkTree = new CheckBox { Text = "保持子文件夹结构", AutoSize = true, BackColor = Color.White, ForeColor = Ink, Dock = DockStyle.Fill, Margin = new Padding(0) };
            gl.Controls.Add(chkTree, 3, 1);

            // 第3行：格式 / 命名
            gl.Controls.Add(MakeLabel("输出格式"), 0, 2);
            cboMode = MakeCombo();
            cboMode.Items.Add("MP3（原样无损导出）");
            cboMode.Items.Add("保留原始格式（FLAC 仍是 FLAC）");
            cboMode.SelectedIndex = 0;
            gl.Controls.Add(cboMode, 1, 2);
            var p3 = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0) };
            p3.Controls.Add(new Label { Text = "命名", AutoSize = true, ForeColor = Ink, Margin = new Padding(0, 7, 6, 0), BackColor = Color.White });
            cboName = MakeCombo();
            cboName.Width = 150;
            cboName.Items.Add("歌手 - 歌名");
            cboName.Items.Add("保持原文件名");
            cboName.SelectedIndex = 0;
            p3.Controls.Add(cboName);
            gl.Controls.Add(p3, 2, 2);
            gl.SetColumnSpan(p3, 2);

            // 第4行：其它
            gl.Controls.Add(MakeLabel("附加"), 0, 3);
            var p4 = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0) };
            chkCover = new CheckBox { Text = "补全歌曲信息与封面", Checked = true, AutoSize = true, BackColor = Color.White, ForeColor = Ink, Margin = new Padding(0, 4, 0, 0) };
            chkDelete = new CheckBox { Text = "转换后删除源文件", AutoSize = true, BackColor = Color.White, ForeColor = Ink, Margin = new Padding(22, 4, 0, 0) };
            p4.Controls.Add(chkCover);
            p4.Controls.Add(chkDelete);
            p4.Controls.Add(new Label { Text = "同名文件", AutoSize = true, ForeColor = Ink, BackColor = Color.White, Margin = new Padding(24, 7, 6, 0) });
            cboConflict = MakeCombo();
            cboConflict.Width = 116;
            cboConflict.Items.Add("自动重命名");
            cboConflict.Items.Add("覆盖");
            cboConflict.Items.Add("跳过");
            cboConflict.SelectedIndex = 0;
            p4.Controls.Add(cboConflict);
            gl.SetColumnSpan(p4, 3);
            gl.Controls.Add(p4, 1, 3);

            setWrap.Controls.Add(gl, 0, 1);
            cardSet.Controls.Add(setWrap);
            root.Controls.Add(cardSet, 0, 3);

            // ---- 操作区
            var act = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Bg };
            act.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 238));
            act.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            act.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 216));
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(0, 12, 0, 0), Margin = new Padding(0) };
            btnStart = MakeButton("开始转换", 128, true);
            btnStop = MakeButton("停止", 86, false);
            btnStop.Enabled = false;
            btnStart.Click += delegate { StartConvert(); };
            btnStop.Click += delegate { StopConvert(); };
            flow.Controls.Add(btnStart);
            flow.Controls.Add(btnStop);
            bar = new SlimBar { Dock = DockStyle.Fill, Margin = new Padding(0, 27, 18, 27) };
            lblProgress = new Label
            {
                Text = "就绪",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = Sub,
                Font = subFont,
                Padding = new Padding(0, 0, 2, 10)
            };
            act.Controls.Add(flow, 0, 0);
            act.Controls.Add(bar, 1, 0);
            act.Controls.Add(lblProgress, 2, 0);
            root.Controls.Add(act, 0, 4);

            // ---- 日志卡片
            var cardLog = new CardPanel { Dock = DockStyle.Fill, Radius = 12, Padding = new Padding(14, 8, 8, 8), Margin = new Padding(0, 4, 0, 0) };
            log = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.White,
                BorderStyle = BorderStyle.None,
                Font = new Font("Microsoft YaHei UI", 8.5F),
                ForeColor = Color.FromArgb(70, 75, 85)
            };
            cardLog.Controls.Add(log);
            root.Controls.Add(cardLog, 0, 5);

            // ---- 底栏：声明、作者、网站与版本
            var foot = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            var footFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                BackColor = Bg,
                Margin = new Padding(0),
                Padding = new Padding(0, 5, 0, 0),
                WrapContents = false
            };
            var lnk = new LinkLabel
            {
                Text = "开源与免责声明",
                AutoSize = true,
                Font = subFont,
                LinkColor = Sub,
                ActiveLinkColor = Accent,
                VisitedLinkColor = Sub,
                LinkBehavior = LinkBehavior.HoverUnderline,
                Margin = new Padding(2, 0, 18, 0)
            };
            lnk.LinkClicked += delegate { ShowDisclaimer(); };
            var lblAuthor = new Label
            {
                Text = "作者：卡特大叔",
                AutoSize = true,
                Font = subFont,
                ForeColor = Sub,
                Margin = new Padding(0, 0, 18, 0)
            };
            var lnkSite = new LinkLabel
            {
                Text = "https://zangbai.com",
                AutoSize = true,
                Font = subFont,
                LinkColor = Sub,
                ActiveLinkColor = Accent,
                VisitedLinkColor = Sub,
                LinkBehavior = LinkBehavior.HoverUnderline,
                Margin = new Padding(0)
            };
            lnkSite.LinkClicked += delegate
            {
                try { System.Diagnostics.Process.Start("https://zangbai.com"); }
                catch { }
            };
            footFlow.Controls.Add(lnk);
            footFlow.Controls.Add(lblAuthor);
            footFlow.Controls.Add(lnkSite);
            var lblVer = new Label
            {
                Text = "NC2P3 v1.0 · 纯本地处理，不联网不上传",
                AutoSize = false,
                Dock = DockStyle.Right,
                Width = 300,
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = Color.FromArgb(166, 166, 171),
                Font = new Font("Microsoft YaHei UI", 8F),
                Padding = new Padding(0, 4, 2, 0)
            };
            foot.Controls.Add(footFlow);
            foot.Controls.Add(lblVer);
            root.Controls.Add(foot, 0, 6);

            Controls.Add(root);

            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            ToggleOutDir();
        }

        Label MakeLabel(string text)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.White,
                ForeColor = Ink,
                Margin = new Padding(0)
            };
        }

        ComboBox MakeCombo()
        {
            return new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = Ink,
                Font = uiFont,
                Margin = new Padding(0, 3, 12, 3)
            };
        }

        RoundButton MakeButton(string text, int w, bool primary)
        {
            var b = new RoundButton();
            b.Text = text;
            b.Width = w;
            b.Height = 34;
            b.Radius = 9;
            b.Margin = new Padding(0, 0, 9, 0);
            if (primary)
            {
                b.Fill = Accent;
                b.FillHover = Ui.AccentHover;
                b.FillDown = Color.FromArgb(0, 95, 200);
                b.Border = Accent;
                b.TextColor = Color.White;
                b.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            }
            else
            {
                b.Fill = Color.White;
                b.FillHover = Color.FromArgb(250, 250, 252);
                b.FillDown = Color.FromArgb(238, 238, 242);
                b.Border = Color.FromArgb(214, 214, 219);
                b.TextColor = Ink;
            }
            return b;
        }

        void ToggleOutDir()
        {
            bool custom = rbCustom.Checked;
            txtOut.Enabled = custom;
            btnBrowse.Enabled = custom;
            chkTree.Enabled = custom;
        }

        /// <summary>文件名列自适应列表宽度</summary>
        void FitNameColumn()
        {
            if (list == null || list.Columns.Count < 4) return;
            int fixedW = list.Columns[0].Width + list.Columns[2].Width + list.Columns[3].Width + 6;
            int rest = list.ClientSize.Width - fixedW;
            if (rest > 140) list.Columns[1].Width = rest;
        }

        // ------------------------------------------------------------------ 声明
        void ShowDisclaimer()
        {
            using (var dlg = new Form())
            {
                dlg.Text = "开源与免责声明";
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.BackColor = Bg;
                dlg.Font = uiFont;
                dlg.ClientSize = new Size(720, 546);
                try { dlg.Icon = Icon; }
                catch { }

                var card = new CardPanel { Dock = DockStyle.Fill, Radius = 12, Padding = new Padding(18, 14, 10, 12) };
                var box = new TextBox
                {
                    Dock = DockStyle.Fill,
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    BorderStyle = BorderStyle.None,
                    BackColor = Color.White,
                    ForeColor = Color.FromArgb(60, 62, 70),
                    Font = new Font("Microsoft YaHei UI", 9F),
                    Text = DisclaimerText()
                };
                card.Controls.Add(box);

                var wrap = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(18, 16, 18, 0) };
                wrap.Controls.Add(card);

                var bottom = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Bg };
                var ok = new RoundButton
                {
                    Text = "知道了",
                    Width = 104,
                    Height = 32,
                    Radius = 8,
                    Fill = Accent,
                    FillHover = Ui.AccentHover,
                    FillDown = Color.FromArgb(0, 95, 200),
                    Border = Accent,
                    TextColor = Color.White,
                    Location = new Point((720 - 104) / 2, 14)
                };
                ok.Click += delegate { dlg.Close(); };
                bottom.Controls.Add(ok);

                dlg.Controls.Add(wrap);
                dlg.Controls.Add(bottom);
                dlg.AcceptButton = ok;
                dlg.CancelButton = ok;
                dlg.Shown += delegate
                {
                    box.SelectionStart = 0;
                    box.SelectionLength = 0;
                    ok.Focus();
                };
                dlg.ShowDialog(this);
            }
        }

        static string DisclaimerText()
        {
            return
                "软件名称：NC2P3（NCM 转 MP3 工具）\r\n" +
                "作者：卡特大叔\r\n" +
                "网站：https://zangbai.com\r\n" +
                "\r\n" +
                "MIT License · 免费开源软件\r\n" +
                "────────────────────────────────────────────\r\n" +
                "\r\n" +
                "本工具为免费开源软件（MIT License），仅供个人学习与合法用途。\r\n" +
                "\r\n" +
                "一、用途\r\n" +
                "1. 仅用于把您本人合法获取的 .ncm 文件转换为通用音频格式，便于在自有设备上播放与备份。\r\n" +
                "2. 请勿用于传播或分发未经授权的版权内容。因使用本工具产生的版权纠纷，由使用者自行承担。\r\n" +
                "\r\n" +
                "二、免责\r\n" +
                "1. 本软件按「现状」（AS IS）提供，不附带任何明示或暗示的担保，包括但不限于适销性、特定用途适用性及不侵权担保。\r\n" +
                "2. 在适用法律允许的最大范围内，作者不对使用或无法使用本软件所造成的任何直接、间接、附带或后果性损失承担责任。\r\n" +
                "3. 您应自行确认所在地区的法律法规，并对自己的使用行为负责。\r\n" +
                "\r\n" +
                "三、隐私\r\n" +
                "程序完全在本地运行，不联网，不收集、不上传任何文件或使用信息。\r\n" +
                "\r\n" +
                "四、第三方组件\r\n" +
                "1. FFmpeg（bin\\ffmpeg.exe）：遵循 LGPL / GPL 许可，版权归 FFmpeg 项目及其贡献者所有。\r\n" +
                "2. .NET Framework：版权归 Microsoft Corporation 所有。\r\n" +
                "3. .ncm 解密算法参考社区公开实现，仅用于格式互操作。\r\n" +
                "\r\n" +
                "五、商标声明\r\n" +
                "本工具与任何音乐平台、软件厂商均无关联，未获其授权或背书。文中涉及的产品名称与商标归其各自所有者所有。\r\n" +
                "\r\n" +
                "六、其他\r\n" +
                "本声明如与 MIT 许可证正文存在冲突，以 MIT 许可证为准。继续使用即表示您已阅读并同意上述内容。\r\n";
        }

        // ------------------------------------------------------------------ 拖拽
        void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        void OnDragDrop(object sender, DragEventArgs e)
        {
            if (running) { Log("转换中，暂不能添加文件。"); return; }
            string[] paths = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (paths == null) return;
            var items = new List<KeyValuePair<string, string>>();
            foreach (string p in paths)
            {
                if (Directory.Exists(p)) CollectFolder(p, items);
                else if (File.Exists(p) && p.ToLower().EndsWith(".ncm"))
                    items.Add(new KeyValuePair<string, string>(p, Path.GetDirectoryName(p)));
            }
            if (items.Count == 0) { Log("拖入的内容里没有 .ncm 文件。"); return; }
            AddItems(items);
        }

        // ------------------------------------------------------------------ 列表
        static void CollectFolder(string dir, List<KeyValuePair<string, string>> items)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.ncm", SearchOption.AllDirectories))
                    items.Add(new KeyValuePair<string, string>(f, dir));
            }
            catch { }
        }

        void AddFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择包含 NCM 文件的文件夹（会自动包含子文件夹）";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var items = new List<KeyValuePair<string, string>>();
                CollectFolder(dlg.SelectedPath, items);
                if (items.Count == 0)
                {
                    MessageBox.Show(this, "该文件夹（含子文件夹）里没有找到 .ncm 文件。", "NC2P3",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                AddItems(items);
            }
        }

        void AddFiles()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 NCM 文件";
                dlg.Filter = "NCM 文件 (*.ncm)|*.ncm|所有文件 (*.*)|*.*";
                dlg.Multiselect = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var items = new List<KeyValuePair<string, string>>();
                foreach (string f in dlg.FileNames)
                    items.Add(new KeyValuePair<string, string>(f, Path.GetDirectoryName(f)));
                AddItems(items);
            }
        }

        void AddItems(List<KeyValuePair<string, string>> items)
        {
            var exist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files) exist.Add(f.Path);

            int added = 0;
            list.BeginUpdate();
            foreach (var kv in items)
            {
                if (exist.Contains(kv.Key)) continue;
                exist.Add(kv.Key);
                long size = 0;
                try { size = new FileInfo(kv.Key).Length; } catch { }
                var it = new ListViewItem(new string[] {
                    "等待", Path.GetFileName(kv.Key), HumanSize(size), ""
                });
                it.ForeColor = Ink;
                list.Items.Add(it);
                var e = new FileEntry { Path = kv.Key, Root = kv.Value, Item = it };
                it.Tag = e;
                files.Add(e);
                added++;
            }
            list.EndUpdate();
            UpdateCount();
            Log(string.Format("已添加 {0} 个文件，共 {1} 个", added, files.Count));
        }

        static string HumanSize(long n)
        {
            if (n < 1024) return n + " B";
            if (n < 1024 * 1024) return (n / 1024.0).ToString("0.0") + " KB";
            if (n < 1024L * 1024 * 1024) return (n / 1048576.0).ToString("0.00") + " MB";
            return (n / 1073741824.0).ToString("0.00") + " GB";
        }

        void RemoveSelected()
        {
            if (running) return;
            if (list.SelectedItems.Count == 0) return;
            foreach (ListViewItem it in list.SelectedItems)
            {
                var e = it.Tag as FileEntry;
                if (e != null) files.Remove(e);
                list.Items.Remove(it);
            }
            UpdateCount();
        }

        void ClearList()
        {
            if (running) return;
            list.Items.Clear();
            files.Clear();
            bar.Value = 0;
            lblProgress.Text = "就绪";
            UpdateCount();
        }

        void UpdateCount()
        {
            lblCount.Text = files.Count > 0 ? string.Format("共 {0} 个文件", files.Count) : "未添加文件";
        }

        void OpenOutput()
        {
            string dir = null;
            if (rbCustom.Checked && Directory.Exists(txtOut.Text.Trim())) dir = txtOut.Text.Trim();
            else if (list.SelectedItems.Count > 0)
            {
                var e = list.SelectedItems[0].Tag as FileEntry;
                if (e != null && rbCustom.Checked) dir = txtOut.Text.Trim();
                else if (e != null) dir = Path.GetDirectoryName(e.Path);
            }
            else if (files.Count > 0) dir = rbCustom.Checked ? txtOut.Text.Trim() : Path.GetDirectoryName(files[0].Path);
            if (dir != null && Directory.Exists(dir)) System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\"");
            else
                MessageBox.Show(this, "还没有可打开的输出文件夹。", "NC2P3",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void BrowseOut()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择导出文件夹";
                if (dlg.ShowDialog(this) == DialogResult.OK) txtOut.Text = dlg.SelectedPath;
            }
        }

        // ------------------------------------------------------------------ 日志
        void Log(string text)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Log), text); return; }
            log.AppendText(text + "\r\n");
        }

        // ------------------------------------------------------------------ 转换
        void StartConvert()
        {
            if (running) return;
            if (files.Count == 0)
            {
                MessageBox.Show(this, "请先添加要转换的 NCM 文件。", "NC2P3",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var o = new ConvertOptions();
            o.ToMp3 = cboMode.SelectedIndex == 0;
            o.KeepTree = chkTree.Checked;
            o.UseMetaName = cboName.SelectedIndex == 0;
            o.WriteCover = chkCover.Checked;
            o.DeleteSource = chkDelete.Checked;
            o.Conflict = cboConflict.SelectedIndex;
            if (rbCustom.Checked)
            {
                string d = txtOut.Text.Trim();
                if (d.Length == 0)
                {
                    MessageBox.Show(this, "请先选择输出文件夹，或改为导出到源文件所在文件夹。", "NC2P3",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try { Directory.CreateDirectory(d); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "输出文件夹不可用：" + ex.Message, "NC2P3",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                o.OutDir = d;
            }

            var todo = new List<FileEntry>();
            foreach (var e in files)
            {
                string st = e.Item.SubItems[0].Text;
                if (st != "完成") todo.Add(e);
            }
            if (todo.Count == 0)
            {
                if (MessageBox.Show(this, "所有文件都已转换完成。要重新转换一遍吗？", "NC2P3",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                todo = new List<FileEntry>(files);
            }

            running = true;
            stopFlag = false;
            btnStart.Enabled = false;
            btnStop.Enabled = true;
            btnAddFolder.Enabled = false;
            btnAddFile.Enabled = false;
            bar.Maximum = todo.Count;
            bar.Value = 0;
            foreach (var e in todo) SetStatus(e, "等待", Ink);
            Log(string.Format("—— 开始转换 {0} 个文件 ——", todo.Count));

            var th = new Thread(delegate () { Work(todo, o); });
            th.IsBackground = true;
            th.Start();
        }

        void Work(List<FileEntry> todo, ConvertOptions o)
        {
            int ok = 0, fail = 0, skip = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < todo.Count; i++)
            {
                if (stopFlag) break;
                var e = todo[i];
                SetStatus(e, "转换中", Accent);
                string name = Path.GetFileName(e.Path);
                try
                {
                    string outPath;
                    string info = Converter.ConvertOne(e.Path, e.Root, o, out outPath);
                    if (info.StartsWith("skipped"))
                    {
                        skip++;
                        SetStatus(e, "跳过", Amber);
                        Log(string.Format("[跳过] {0}：同名文件已存在", name));
                    }
                    else
                    {
                        ok++;
                        SetStatus(e, "完成", Green);
                        SetOutName(e, Path.GetFileName(outPath ?? ""));
                        Log(string.Format("[完成] {0} → {1}（{2}）", name, Path.GetFileName(outPath ?? ""), info));
                    }
                }
                catch (Exception ex)
                {
                    fail++;
                    SetStatus(e, "失败", Red);
                    string msg = ex is NcmException ? ex.Message : (ex.GetType().Name + "：" + ex.Message);
                    Log(string.Format("[失败] {0}：{1}", name, msg));
                }
                SetProgress(i + 1, todo.Count);
            }
            Finish(ok, fail, skip, sw.Elapsed.TotalSeconds);
        }

        void SetStatus(FileEntry e, string status, Color color)
        {
            if (InvokeRequired) { BeginInvoke(new Action<FileEntry, string, Color>(SetStatus), e, status, color); return; }
            if (e.Item == null) return;
            e.Item.SubItems[0].Text = status;
            e.Item.ForeColor = color;
        }

        void SetOutName(FileEntry e, string name)
        {
            if (InvokeRequired) { BeginInvoke(new Action<FileEntry, string>(SetOutName), e, name); return; }
            if (e.Item == null) return;
            e.Item.SubItems[3].Text = name;
        }

        void SetProgress(int cur, int total)
        {
            if (InvokeRequired) { BeginInvoke(new Action<int, int>(SetProgress), cur, total); return; }
            if (cur <= bar.Maximum) bar.Value = cur;
            lblProgress.Text = string.Format("{0}/{1}  ({2:0}%)", cur, total, total > 0 ? cur * 100.0 / total : 0);
        }

        void Finish(int ok, int fail, int skip, double secs)
        {
            if (InvokeRequired) { BeginInvoke(new Action<int, int, int, double>(Finish), ok, fail, skip, secs); return; }
            running = false;
            btnStart.Enabled = true;
            btnStop.Enabled = false;
            btnAddFolder.Enabled = true;
            btnAddFile.Enabled = true;
            lblProgress.Text = string.Format("完成 {0}/{1}", ok, ok + fail + skip);
            Log(string.Format("—— 结束：成功 {0}，失败 {1}，跳过 {2}，用时 {3:0.0} 秒 ——", ok, fail, skip, secs));
            if (fail > 0)
                MessageBox.Show(this, string.Format("转换结束：成功 {0} 个，失败 {1} 个，跳过 {2} 个。\n失败原因见下方日志。", ok, fail, skip),
                    "NC2P3", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else
                MessageBox.Show(this, string.Format("全部完成！成功 {0} 个，跳过 {1} 个。", ok, skip),
                    "NC2P3", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void StopConvert()
        {
            if (!running) return;
            stopFlag = true;
            Log("正在停止…（当前文件处理完就结束）");
        }
    }
}
