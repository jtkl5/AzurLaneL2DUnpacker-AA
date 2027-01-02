using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    internal class DrawerButton : Button
    {
        protected readonly StateTransition transition;
        private readonly bool primary, danger;
        private readonly string icon;
        private bool hover, selected;

        internal DrawerButton(string label, bool primary = false, bool danger = false, string icon = null)
        {
            this.primary = primary;
            this.danger = danger;
            this.icon = icon;
            Text = label;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            SetStyle(PreviewTheme.PaintStyles, true);
            Font = UiTheme.F(9, primary ? FontStyle.Bold : FontStyle.Regular);
            Cursor = Cursors.Hand;
            transition = new StateTransition(this);
        }

        internal bool Selected
        {
            get { return selected; }
            set { selected = value; transition.Set(hover, selected); }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; transition.Set(true, selected); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; transition.Set(false, selected); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent == null ? PreviewTheme.BarBg : Parent.BackColor);
            float t = Math.Max(transition.Hot, transition.Active);
            Color fill = primary ? PreviewTheme.LerpColor(PreviewTheme.Accent, PreviewTheme.AccentLight, t) :
                danger ? PreviewTheme.LerpColor(PreviewTheme.DangerBg, Color.MistyRose, t) :
                PreviewTheme.LerpColor(PreviewTheme.CardBg, PreviewTheme.AccentSoft, t);
            Color edge = primary ? fill : danger ? PreviewTheme.Danger :
                PreviewTheme.LerpColor(PreviewTheme.BorderMid, PreviewTheme.AccentBorder, t);
            Color ink = primary ? Color.White : danger ? PreviewTheme.Danger :
                PreviewTheme.LerpColor(PreviewTheme.InkPrimary, PreviewTheme.Accent, t);
            if (!Enabled) { fill = PreviewTheme.BarSub; edge = PreviewTheme.BorderSubtle; ink = PreviewTheme.InkMuted; }
            PreviewTheme.Box(g, ClientRectangle, PreviewTheme.Px(this, 8), fill, edge, 1);
            Rectangle label = ClientRectangle;
            int d = PreviewTheme.Px(this, 16), y = (Height - d) / 2;
            if (icon == "close")
                PreviewTheme.DrawClose(g, new Rectangle((Width - d) / 2, y, d, d), ink);
            else if (icon == "play")
            {
                PreviewTheme.DrawPlay(g, new Rectangle(Width / 10, y, d, d), ink);
                label.X += d;
                label.Width -= d;
            }
            else if (icon == "menu")
            {
                label.Width -= d;
                PreviewTheme.DrawTriangle(g, new Rectangle(Width - d - 6, y, d, d), ink, ArrowDirection.Down);
            }
            TextRenderer.DrawText(g, Text, Font, label, ink, PreviewTheme.LabelFlags | TextFormatFlags.HorizontalCenter);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4));
        }
    }

    internal sealed partial class LivePreviewForm
    {
        private readonly ToolTip tips = new ToolTip();
        private readonly Panel editor = new Panel();
        private readonly Button options = new DrawerToggleButton { Text = "语音与互动", Font = UiTheme.F(9F, FontStyle.Bold) };
        private int editorPage = 1;
        private readonly Label subtitle = new Label();
        private readonly TextBox dialogue = new TextBox { Multiline = true, ReadOnly = true, Width = 220,
            Height = 78, ScrollBars = ScrollBars.Vertical, BackColor = UiTheme.Bg, ForeColor = UiTheme.TextColor,
            BorderStyle = BorderStyle.None, Margin = new Padding(0, 4, 0, 6), ShortcutsEnabled = true };
        private readonly Label notice = new Label();
        private readonly Label linkSummary = new Label { ForeColor = PreviewTheme.InkPrimary, AutoEllipsis = true };
        private readonly Button relink = new DrawerButton("更新并重新关联", true);
        private readonly CheckBox interact = Option("触摸", "触摸互动");
        private readonly CheckBox outlines = Option("触点", "显示触点");
        private readonly CheckBox sound = Option("语音", "播放语音");
        private readonly CheckBox automatic = Option("自动", "自动互动");
        private readonly ComboBox zones = Picker(), clicks = Picker(), drags = Picker(), bindings = Picker(), library = Picker();
        private readonly NumericUpDown delay = new NumericUpDown { Minimum = -10000, Maximum = 10000, Increment = 50, Width = 104 };
        private readonly Button draw = new DrawerButton("移动触点");
        private bool binding, fetching;
        private TouchZone Zone { get { return zones.SelectedItem as TouchZone; } }

        private static CheckBox Option(string text, string name)
        {
            return new TogglePill { Text = text, AccessibleName = name };
        }

        private readonly Label[] ruleStats = new Label[3];
        private readonly EdgeRail edgeRail = new EdgeRail();
        private readonly Timer drawerTimer = new Timer { Interval = 16 };
        private readonly System.Diagnostics.Stopwatch drawerClock = new System.Diagnostics.Stopwatch();
        private int drawerFrom;
        private bool drawerOpen, slidingRail;
        private LoadingFadeCover pageFade;

        private void SetDrawerOpen(bool open, bool immediate = false)
        {
            drawerTimer.Stop();
            drawerClock.Reset();
            drawerOpen = open;
            SyncEditMode();
            ((DrawerToggleButton)options).DrawerOpen = open;
            if (pageFade != null) { pageFade.Dispose(); pageFade = null; }
            bool snap = immediate || !Application.MessageLoop || !Visible || !IsHandleCreated || immersed || loadingChromeHidden;
            Control canvas = editor.Parent;
            canvas.SuspendLayout();
            try
            {
                slidingRail = false;
                if (snap)
                {
                    editor.Width = Px(308);
                    editor.Visible = open && !immersed && !loadingChromeHidden;
                    edgeRail.Width = edgeRail.RailWidth;
                    edgeRail.Visible = !open && !immersed && !loadingChromeHidden;
                    return;
                }
                // The content stays at full width and is clipped by its lane while sliding.
                drawerFrom = editor.Visible ? editor.Width : edgeRail.Width;
                edgeRail.Visible = false;
                editor.Width = drawerFrom;
                editor.Visible = true;
                drawerClock.Restart();
                drawerTimer.Start();
            }
            finally { canvas.ResumeLayout(true); }
        }

        private void SlideDrawer(object sender, EventArgs e)
        {
            if (!Visible || !IsHandleCreated) { SetDrawerOpen(drawerOpen, true); return; }
            float t = (float)drawerClock.Elapsed.TotalMilliseconds / (slidingRail ? 140 : 180);
            int target = slidingRail ? edgeRail.RailWidth : drawerOpen ? Px(308) : 0;
            int width = drawerFrom + (int)Math.Round((target - drawerFrom) * PreviewTheme.EaseOut(t));
            if (slidingRail) edgeRail.Width = width;
            else editor.Width = width;
            if (t >= 1)
            {
                if (!slidingRail && !drawerOpen && !immersed && !loadingChromeHidden)
                {
                    editor.Visible = false;
                    editor.Width = Px(308);
                    slidingRail = true;
                    edgeRail.Width = drawerFrom = 0;
                    edgeRail.Visible = true;
                    drawerClock.Restart();
                }
                else { drawerTimer.Stop(); drawerClock.Reset(); }
            }
            surface.Render();
        }

        private sealed class EdgeRail : Control
        {
            private readonly StateTransition transition;
            internal int RailWidth
            {
                get
                {
                    int glyph = Math.Max(TextRenderer.MeasureText("互", Font, Size.Empty, TextFormatFlags.NoPadding).Width,
                        TextRenderer.MeasureText("动", Font, Size.Empty, TextFormatFlags.NoPadding).Width);
                    return Math.Max(PreviewTheme.Px(this, 24), glyph + PreviewTheme.Px(this, 8));
                }
            }

            internal EdgeRail()
            {
                SetStyle(PreviewTheme.PaintStyles, true);
                Dock = DockStyle.Right;
                Cursor = Cursors.Hand;
                AccessibleName = "展开语音与互动面板";
                BackColor = PreviewTheme.BarSub;
                Font = UiTheme.F(9, FontStyle.Bold);
                transition = new StateTransition(this);
            }
            protected override void OnMouseEnter(EventArgs e) { transition.Set(true, false); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { transition.Set(false, false); base.OnMouseLeave(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(BackColor);
                using (var pen = new Pen(PreviewTheme.BorderSubtle)) g.DrawLine(pen, 0, 0, 0, Height);
                int x = PreviewTheme.Px(this, 2), w = RailWidth - 2 * x;
                int line = Math.Max(Font.Height, PreviewTheme.Px(this, 20));
                int h = Math.Max(PreviewTheme.Px(this, 72), 2 * line + w + 4 * x), y = (Height - h) / 2;
                float hot = transition.Hot;
                Color ink = PreviewTheme.LerpColor(PreviewTheme.InkSecondary, PreviewTheme.Accent, hot);
                PreviewTheme.Box(g, new Rectangle(x, y, w, h), w / 2,
                    PreviewTheme.LerpColor(PreviewTheme.CardBg, PreviewTheme.AccentSoft, hot),
                    PreviewTheme.LerpColor(PreviewTheme.BorderSubtle, PreviewTheme.AccentBorder, hot), 1);
                PreviewTheme.DrawTriangle(g, new Rectangle(x + w / 6, y + h / 8, w * 2 / 3, w * 2 / 3), ink, ArrowDirection.Left);
                for (int i = 0; i < 2; i++)
                    TextRenderer.DrawText(g, i == 0 ? "互" : "动", Font, new Rectangle(x, y + h - 2 * x - line * (2 - i), w, line),
                        ink, PreviewTheme.LabelFlags | TextFormatFlags.HorizontalCenter);
            }
        }

        private static ComboBox Picker()
        {
            return new LightComboBox { DropDownWidth = PreviewTheme.Px(null, 272), Font = UiTheme.F(9, FontStyle.Regular) };
        }

        private sealed class EditorTabButton : DrawerButton
        {
            internal EditorTabButton(string name) : base(name) { }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(PreviewTheme.BarBg);
                float active = transition.Active;
                Color ink = PreviewTheme.LerpColor(PreviewTheme.InkSecondary, PreviewTheme.Accent,
                    Math.Max(active, transition.Hot * .8f));
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, ink, PreviewTheme.LabelFlags | TextFormatFlags.HorizontalCenter);
                int h = PreviewTheme.Px(this, 3), w = (int)((Width - PreviewTheme.Px(this, 18)) * active);
                PreviewTheme.Box(g, new Rectangle((Width - w) / 2, Height - h, w, h), h / 2,
                    PreviewTheme.Accent, Color.Empty, 0);
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -5, -6));
            }
        }

        private sealed class DrawerCard : Panel
        {
            internal DrawerCard()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                BackColor = PreviewTheme.CardBg;
            }
            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(Parent.BackColor);
                PreviewTheme.Box(e.Graphics, ClientRectangle, PreviewTheme.Px(this, 10), BackColor, PreviewTheme.BorderSubtle, 1);
            }
        }

        private Panel Card(Panel page, int top, int height, string title)
        {
            int p = Px(12);
            var card = new DrawerCard { Padding = new Padding(p), Margin = new Padding(0, 0, 0, Px(10)) };
            Place(page, card, top, height);
            if (title != null) Place(card, new Label { Text = title, Font = UiTheme.F(9.5f, FontStyle.Bold),
                ForeColor = PreviewTheme.InkPrimary, TextAlign = ContentAlignment.MiddleLeft }, 10, 22);
            return card;
        }

        private void Place(Panel parent, Control item, int top, int height)
        {
            int p = Px(12);
            item.SetBounds(p, Px(top), parent.ClientSize.Width - 2 * p, Px(height));
            item.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            parent.Controls.Add(item);
        }

        private void Actions(Panel card, int top, params Control[] items)
        {
            var row = new TableLayoutPanel { ColumnCount = items.Length, RowCount = 1 };
            Place(card, row, top, 34);
            for (int i = 0; i < items.Length; i++)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / items.Length));
                items[i].Dock = DockStyle.Fill;
                items[i].Margin = new Padding(i == 0 ? 0 : Px(3), 0, i == items.Length - 1 ? 0 : Px(3), 0);
                row.Controls.Add(items[i], i, 0);
            }
        }

        private static Label EditorHint(string text)
        {
            return new Label { Text = text, ForeColor = PreviewTheme.InkSecondary,
                Font = UiTheme.F(8.5F, FontStyle.Regular), UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
        }

        private sealed class OathSwitch : CheckBox
        {
            private readonly StateTransition transition;
            internal string Subtitle = "载入语音包后自动匹配";

            internal OathSwitch()
            {
                AutoSize = false;
                Cursor = Cursors.Hand;
                AccessibleName = "使用誓约后语音";
                Font = UiTheme.F(9.5F, FontStyle.Bold);
                BackColor = PreviewTheme.DrawerBg;
                FlatStyle = FlatStyle.Flat;
                SetStyle(PreviewTheme.PaintStyles, true);
                transition = new StateTransition(this);
            }

            protected override void OnCheckedChanged(EventArgs e)
            {
                transition.Set(false, Checked);
                base.OnCheckedChanged(e);
            }

            private int Px(int value) { return PreviewTheme.Px(this, value); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(BackColor);
                float oathT = transition.Active;
                PreviewTheme.Box(g, ClientRectangle, Px(10),
                    PreviewTheme.LerpColor(PreviewTheme.CardBg, PreviewTheme.GoldBg, oathT),
                    PreviewTheme.LerpColor(PreviewTheme.BorderSubtle, PreviewTheme.GoldBd, oathT), 1);
                PreviewTheme.DrawRing(g, new Rectangle(Px(10), Px(12), Px(18), Px(18)),
                    PreviewTheme.LerpColor(PreviewTheme.InkSecondary, PreviewTheme.Gold, oathT));
                int x = Width - Px(54), y = Px(11), h = Px(22), d = Px(3);
                PreviewTheme.Box(g, new Rectangle(x, y, Px(42), h), h / 2,
                    PreviewTheme.LerpColor(PreviewTheme.BorderMid, PreviewTheme.Gold, oathT), Color.Empty, 0);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.White, x + d + oathT * (Px(42) - h), y + d, h - 2*d, h - 2*d);
                TextRenderer.DrawText(g, "誓约语音 · " + (Checked ? "誓约后" : "誓约前"), Font,
                    new Rectangle(Px(32), y, x - Px(36), h),
                    PreviewTheme.LerpColor(PreviewTheme.InkPrimary, Color.FromArgb(146, 94, 10), oathT), PreviewTheme.LabelFlags);
                using (var small = new Font(Font.FontFamily, 8.5F))
                    TextRenderer.DrawText(g, Subtitle, small, new Rectangle(Px(12), Px(37), Width - Px(24), h),
                        PreviewTheme.InkSecondary, PreviewTheme.LabelFlags);
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4));
            }
        }

        private readonly OathSwitch oath = new OathSwitch();

        private void UpdateOath()
        {
            var live = model as CubismModel;
            if (live != null) live.OathRing = oath.Checked;
            surface.HarborOathed = oath.Checked;
            oath.Invalidate();
            if (voices == null)
            {
                oath.Subtitle = "载入语音包后自动匹配";
                return;
            }
            voices.Oath = oath.Checked;
            oath.Subtitle = voices.OathCount == 0 ? "无誓约后语音，沿用原声" :
                voices.OathCount + " 条誓约后语音 · 缺少时沿用原声";
            string selected = voices.ForMode(library.SelectedItem as string);
            if (selected != null) library.SelectedItem = selected;
            if (library.SelectedIndex < 0 && library.Items.Count > 0) library.SelectedIndex = 0;
        }

        private void ChangeOath()
        {
            if (binding || profile == null) return;
            if (!manualPreview && audio.Cue != null && voices != null)
            {
                string previous = audio.Cue;
                voices.Oath = oath.Checked;
                if (string.IsNullOrEmpty(activeCue) && voices.ForMode(previous) != previous) StopVoice();
            }
            UpdateOath();
            DrawTime(lastFrame);
            try
            {
                VoiceSource.SaveOath(modelPath, oath.Checked);
                ShowNotice((oath.Checked ? "誓约后" : "誓约前") + " · 下次互动生效");
            }
            catch (Exception ex) { ShowNotice("誓约状态仅本次有效。 " + ex.Message); }
        }

        private void BuildInteractionPanel(TableLayoutPanel layout)
        {
            editor.Dock = DockStyle.Right;
            editor.Width = Px(308);
            editor.BackColor = PreviewTheme.DrawerBg;
            editor.Padding = new Padding(1, 0, 0, 0);
            editor.Visible = false;
            editor.Paint += delegate(object sender, PaintEventArgs e)
            { using (var pen = new Pen(PreviewTheme.BorderMid)) e.Graphics.DrawLine(pen, 0, 0, 0, editor.Height); };
            var canvas = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            edgeRail.Width = edgeRail.RailWidth;
            edgeRail.Click += delegate { options.PerformClick(); };
            canvas.Controls.AddRange(new Control[] { surface, editor, edgeRail });
            layout.Controls.Add(canvas, 0, 2);
            drawerTimer.Tick += SlideDrawer;
            VisibleChanged += delegate { if (!Visible && drawerTimer.Enabled) SetDrawerOpen(drawerOpen, true); };

            var content = new Panel { Dock = DockStyle.Left, Width = editor.Width - 1 };
            editor.Controls.Add(content);
            var header = new TableLayoutPanel { Dock = DockStyle.Top, Height = Px(46), ColumnCount = 4,
                RowCount = 1, BackColor = PreviewTheme.BarBg, Margin = Padding.Empty, Padding = new Padding(Px(8), 0, Px(8), 1) };
            header.Paint += delegate(object sender, PaintEventArgs e) {
                using (var pen = new Pen(PreviewTheme.BorderSubtle)) e.Graphics.DrawLine(pen, 0, header.Height-1, header.Width, header.Height-1);
            };
            int pageCount = spine ? 2 : 3;
            for (int i = 0; i < 3; i++) header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, i < pageCount ? 100f / pageCount : 0));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(32)));
            var body = new Panel { Dock = DockStyle.Fill, BackColor = PreviewTheme.DrawerBg };
            content.Controls.Add(body);
            content.Controls.Add(header);
            var pages = new Panel[pageCount];
            var tabs = new EditorTabButton[pageCount];
            string[] tabNames = { "触点编辑", "语音", "规则关联" };
            for (int i = 0; i < pageCount; i++)
            {
                var page = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Visible = i == editorPage,
                    Size = new Size(content.Width, Px(640)), AutoScrollMargin = new Size(0, Px(12)),
                    BackColor = body.BackColor, Margin = Padding.Empty };
                pages[i] = page;
                body.Controls.Add(page);
                var tab = new EditorTabButton(tabNames[i]) { Dock = DockStyle.Fill, Margin = Padding.Empty,
                    Selected = i == editorPage, Font = UiTheme.F(10F, FontStyle.Bold) };
                tabs[i] = tab;
                header.Controls.Add(tab, i < 2 ? 1 - i : i, 0);
                int index = i;
                tab.Click += delegate
                {
                    if (editorPage == index) return;
                    if (pageFade != null) pageFade.Dispose();
                    pageFade = drawerTimer.Enabled ? null : LoadingFadeCover.FreezeControl(body);
                    editorPage = index;
                    SyncEditMode();
                    if (index == 0) outlines.Checked = true;
                    SetDrawing(false);
                    for (int n = 0; n < pageCount; n++)
                    { pages[n].Visible = n == index; tabs[n].Selected = n == index; tabs[n].Invalidate(); }
                    if (pageFade != null) pageFade.Fade(160);
                    surface.SelectedZone = surface.EditMode ? Zone : null;
                    surface.Invalidate();
                };
            }
            var close = new DrawerButton("", icon: "close") { AccessibleName = "收起语音与互动面板",
                Size = new Size(Px(26), Px(26)), Anchor = AnchorStyles.Right, Margin = Padding.Empty };
            tips.SetToolTip(close, close.AccessibleName);
            close.Click += delegate { options.PerformClick(); };
            header.Controls.Add(close, 3, 0);

            var add = new DrawerButton("新增");
            var remove = new DrawerButton("删除", danger: true);
            var restore = new DrawerButton("恢复默认");
            var trial = new DrawerButton("试播动作", true);
            var listen = new DrawerButton("试听语音", true, icon: "play");
            var stop = new DrawerButton("停止");
            var locate = new DrawerButton("自动匹配");
            var refreshWords = new DrawerButton("读取字幕");
            var importWords = new DrawerButton("导入字幕");
            var browse = new DrawerButton("导入语音");

            var select = Card(pages[0], 12, 126, "编辑触点");
            Place(select, zones, 38, 32);
            Actions(select, 80, draw, add, remove);
            var actions = Card(pages[0], 148, 350, "动作与语音绑定");
            int top = 36;
            foreach (var box in new[] { clicks, drags, bindings })
            {
                Place(actions, EditorHint(box == clicks ? "点击动作" : box == drags ? "拖动动作" : "绑定语音"), top, 19);
                Place(actions, box, top + 22, 32);
                top += 62;
            }
            Actions(actions, 226, trial, restore);
            Place(actions, EditorHint("编辑模式下点击画布仅选中或移动触点，不触发互动。\n修改会自动保存到当前皮肤。"), 270, 68);

            tips.SetToolTip(oath, "同一角色的皮肤共享此开关。手动绑定与试听始终播放所选文件。");
            oath.CheckedChanged += delegate { ChangeOath(); };
            Place(pages[1], oath, 12, 68);
            var voiceCard = Card(pages[1], 90, 238, "当前试听语音");
            Place(voiceCard, library, 38, 32);
            Place(voiceCard, EditorHint("台词字幕"), 76, 20);
            var frame = new DrawerCard { BackColor = PreviewTheme.BarSub, Padding = new Padding(Px(8)) };
            Place(voiceCard, frame, 100, 80);
            dialogue.BackColor = frame.BackColor;
            dialogue.ForeColor = PreviewTheme.InkPrimary;
            dialogue.Dock = DockStyle.Fill;
            frame.Controls.Add(dialogue);
            Actions(voiceCard, 192, listen, stop);
            var manage = Card(pages[1], 338, 212, "语音与字幕管理");
            var delayLabel = EditorHint("播放延迟 · 毫秒");
            Place(manage, delayLabel, 38, 26);
            delayLabel.Width = Math.Max(1, delayLabel.Width - Px(110));
            delay.SetBounds(manage.ClientSize.Width - Px(114), Px(39), Px(102), Px(26));
            delay.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            manage.Controls.Add(delay);
            delay.BringToFront();
            Actions(manage, 72, locate, browse);
            Actions(manage, 114, refreshWords, importWords);
            Place(manage, EditorHint("自动匹配当前角色，或导入本地语音。\n字幕显示在画面下方。"), 158, 42);

            if (!spine)
            {
                var stats = Card(pages[2], 12, 84, null);
                var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
                stats.Controls.Add(grid);
                grid.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
                grid.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
                string[] names = { "国服规则", "限时阶段", "互动触点" };
                for (int i = 0; i < names.Length; i++)
                {
                    grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f/3));
                    ruleStats[i] = new Label { Font = UiTheme.F(16, FontStyle.Bold), ForeColor = PreviewTheme.Accent,
                        Dock = DockStyle.Fill, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleCenter };
                    grid.Controls.Add(ruleStats[i], i, 0);
                    var label = EditorHint(names[i]);
                    label.Dock = DockStyle.Fill;
                    label.Margin = Padding.Empty;
                    label.TextAlign = ContentAlignment.MiddleCenter;
                    grid.Controls.Add(label, i, 1);
                }
                var links = Card(pages[2], 106, 220, "Live2D 自动关联");
                Place(links, linkSummary, 42, 76);
                Place(links, relink, 124, 34);
                Place(links, EditorHint("更新国服互动规则，保留手动绑定。\n网络不可用时继续使用本地规则。"), 166, 42);
                tips.SetToolTip(relink, "更新公共关联配置并重新匹配当前模型，保留手动编辑的触点和绑定。");
                relink.Click += async delegate
                {
                    relink.Enabled = false;
                    linkSummary.Text = "正在更新关联配置…";
                    try
                    {
                        string result = await LiveCatalog.Update(true);
                        if (IsDisposed || Disposing) return;
                        UpdateLinkSummary(model as CubismModel);
                        ShowNotice(result + " 重新打开预览后生效。");
                    }
                    catch (Exception ex)
                    {
                        if (!IsDisposed && !Disposing)
                        {
                            UpdateLinkSummary(model as CubismModel);
                            ShowNotice(ex.Message);
                        }
                    }
                    finally { if (!IsDisposed && !Disposing) relink.Enabled = true; }
                };
            }
            tips.SetToolTip(zones, "选中的触点会显示为金色。也可直接点击画面中的触点。");
            tips.SetToolTip(draw, "点击或拖动触点，保留动作绑定。自定义触点默认跟随画面部件；按住 Shift 可固定位置。");
            tips.SetToolTip(clicks, "选择点击此触点时播放的动作；列表中的实际动作标识保持原样。");
            tips.SetToolTip(drags, "有配套动作时可按拖动方向自动选择，也可手动指定动作。");
            tips.SetToolTip(bindings, "编辑触点的语音，或保留自动匹配。");
            tips.SetToolTip(browse, "选择游戏 .b / .acb 语音包，或 WAV 文件。");
            tips.SetToolTip(interact, "点击或拖动圆形触点。左键平移，滚轮缩放。");
            tips.SetToolTip(outlines, "显示触点和悬停提示，隐藏后仍可互动。");
            tips.SetToolTip(automatic, "空闲时定期播放主界面台词或动作。");
            tips.SetToolTip(clips, "选择动作后试播，结束后返回待机。");
            options.Click += delegate
            {
                SetDrawerOpen(!drawerOpen);
                if (drawerOpen && editorPage == 0) outlines.Checked = true;
                else SetDrawing(false);
                surface.SelectedZone = drawerOpen && editorPage == 0 ? Zone : null;
                surface.Invalidate();
                surface.Focus();
            };
            outlines.CheckedChanged += delegate { surface.ShowZones = outlines.Checked; surface.Invalidate(); };
            outlines.Checked = true;
            interact.CheckedChanged += delegate
            {
                if (binding) return;
                profile.DisableTouch = !interact.Checked;
                SaveProfile();
            };
            automatic.CheckedChanged += delegate
            {
                if (binding) return;
                profile.AutoPlay = automatic.Checked;
                nextAuto = DateTime.UtcNow.AddSeconds(26);
                SaveProfile();
            };
            sound.CheckedChanged += delegate
            {
                if (binding) return;
                profile.Muted = !sound.Checked;
                SaveProfile();
                if (!sound.Checked) { StopVoice(); effect.Dispose(); }
                else if (voices == null) FetchAudio(null, false);
                else { PrepareVoice(activeCue, false); SyncVoice(playing, true); }
            };
            delay.ValueChanged += delegate
            {
                if (binding) return;
                profile.Delay = (int)delay.Value;
                SaveProfile();
                if (!manualPreview && audio.Cue != null) { PrepareVoice(activeCue, false); SyncVoice(playing, true); }
            };
            zones.SelectedIndexChanged += delegate { if (!binding) SelectZone(); };
            clicks.SelectionChangeCommitted += delegate { if (Zone != null) { Zone.Click = Choice(clicks); Zone.ManualClick=true; SaveProfile(); } };
            drags.SelectionChangeCommitted += delegate { if (Zone != null) { Zone.Drag = Choice(drags); Zone.ManualDrag=true; SaveProfile(); } };
            bindings.SelectionChangeCommitted += delegate { if (Zone != null) { Zone.Cue = Choice(bindings); SaveProfile(); } };
            draw.Click += delegate { SetDrawing(!surface.Editing); };
            surface.PointSelected += delegate(TouchZone zone) { zones.SelectedItem = zone; };
            surface.PointMoved += delegate(PointF targetCenter)
            {
                if (Zone == null) return;
                bool custom = string.IsNullOrEmpty(Zone.Drawable);
                TouchZone follow = null;
                if (custom && (ModifierKeys & Keys.Shift) == 0)
                    follow = surface.EnclosedMarker(Zone.CenteredBox(model, targetCenter));
                SetDrawing(false);
                if (surface.InTransition || !Zone.MoveCenter(model, targetCenter, follow))
                {
                    ShowNotice("请等动作结束并切换到该触点可见的画面再移动触点，原设置已保留。");
                    return;
                }
                if (custom) ShowNotice(follow == null ? "自定义触点已固定位置" : "自定义触点跟随「" + follow.Name + "」");
                surface.TargetsChanged();
                SaveProfile();
                surface.Invalidate();
            };
            add.Click += delegate
            {
                if (profile.Zones.Count >= 100) return;
                string initial = InteractionProfile.Find(model, "touch_body", "touch", "main_1", "1");
                var zone = new TouchZone { ZoneId = Guid.NewGuid().ToString("N"), Name = "自定义 " + (profile.Zones.Count + 1),
                    Click = clips.SelectedIndex == 0 && initial.Length > 0 ? initial : clips.Text };
                zone.SetBounds(new RectangleF(.35f, .35f, .3f, .3f));
                profile.Zones.Insert(0, zone);
                BindProfile();
                SetDrawing(true);
                SaveProfile();
            };
            remove.Click += delegate
            {
                if (Zone == null) return;
                profile.MarkRemoved(Zone);
                profile.Zones.Remove(Zone);
                BindProfile();
                SaveProfile();
            };
            restore.Click += delegate
            {
                ResetInteraction();
                StartClip(currentIdle, null, false);
                profile.Zones = InteractionProfile.Defaults(model, modelPath).Zones;
                profile.Removed=null;
                BindProfile();
                SaveProfile();
            };
            trial.Click += delegate { if (Zone != null) TriggerZone(Zone); };
            listen.Click += delegate
            {
                if (library.SelectedIndex < 0) return;
                string requested = library.Text, file;
                if (voices == null || !voices.Files.TryGetValue(requested, out file) || !File.Exists(file))
                {
                    ShowNotice("找不到这条语音，请重新匹配或导入语音。");
                    return;
                }
                NoteUserInput();
                StartClip(model.Clips.Count > 0 ? model.Clips[0].Label : "", null, false);
                manualPreview = true;
                PrepareVoice(requested, true);
                if (audio.Cue == null) { manualPreview = false; return; }
                Seek(0);
                Play(true);
            };
            stop.Click += delegate { ResetInteraction(); StartClip(currentIdle, null, false); };
            locate.Click += delegate { FetchAudio(null, true); };
            library.SelectedIndexChanged += delegate { ShowDialogue(); };
            tips.SetToolTip(refreshWords, "从游戏资源目录或模拟器读取最新中文台词");
            tips.SetToolTip(importWords, "选择游戏的 ship_skin_words 文件或 JSON 台词表");
            refreshWords.Click += async delegate
            {
                refreshWords.Enabled = importWords.Enabled = false;
                ShowNotice("正在读取游戏台词…");
                try
                {
                    int count = await Task.Run(() => VoiceSource.RefreshWords(modelPath));
                    if (!IsDisposed) WordsUpdated(count);
                }
                catch (Exception ex) { if (!IsDisposed) ShowNotice(ex.Message); }
                finally { if (!IsDisposed) refreshWords.Enabled = importWords.Enabled = true; }
            };
            importWords.Click += delegate
            {
                using (var file = new OpenFileDialog { Filter = "中文台词表|ship_skin_words;*.json|所有文件|*.*", Title = "选择游戏台词文件或 JSON 台词表" })
                {
                    if (file.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        WordsUpdated(VoiceSource.ImportWords(file.FileName));
                    }
                    catch (Exception ex) { ShowNotice(ex.Message); }
                }
            };
            browse.Click += delegate
            {
                using (var file = new OpenFileDialog { Filter = "游戏语音包或 WAV 文件|*.b;*.acb;*.wav", Title = "选择语音包或文件夹中的任意 WAV" })
                {
                    if (file.ShowDialog(this) != DialogResult.OK) return;
                    string source = file.FileName;
                    if (source.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) source = Path.GetDirectoryName(source);
                    FetchAudio(source, true);
                }
            };
        }

        private sealed class UnavailableChoice
        {
            internal readonly string Value;
            private readonly string caption;
            internal UnavailableChoice(string value, string status)
            {
                Value = value;
                caption = value + "（" + status + "）";
            }
            public override string ToString() { return caption; }
        }

        private static string Choice(ComboBox box)
        {
            var unavailable = box.SelectedItem as UnavailableChoice;
            if (unavailable != null) return unavailable.Value;
            object selected = box.SelectedItem;
            string value = box.SelectedIndex > 0 ? Convert.ToString(box.SelectedItem) : "";
            ClearUnavailable(box);
            if (selected != null) box.SelectedItem = selected;
            return value;
        }

        private static void ClearUnavailable(ComboBox box)
        {
            for (int i = box.Items.Count - 1; i >= 0; i--)
                if (box.Items[i] is UnavailableChoice) box.Items.RemoveAt(i);
        }

        private static void ShowChoice(ComboBox box, string value, string missingStatus)
        {
            // A missing binding belongs only to the selected zone.
            box.SelectedIndex = -1;
            ClearUnavailable(box);
            if (string.IsNullOrEmpty(value)) { box.SelectedIndex = 0; return; }
            int index = box.Items.IndexOf(value);
            if (index < 0) index = box.Items.Add(new UnavailableChoice(value, missingStatus));
            box.SelectedIndex = index;
        }

        private void ShowDialogue()
        {
            dialogue.Text = library.SelectedIndex < 0 ? "" :
                VoiceSource.Subtitle(modelPath, library.Text) ?? (library.Text.EndsWith("_ex1100", StringComparison.OrdinalIgnoreCase) ?
                    "这条誓约后语音暂无中文字幕" : "这条语音暂无中文字幕");
        }

        private void WordsUpdated(int count)
        {
            ShowDialogue();
            if (captionCue != null)
            {
                caption = VoiceSource.Subtitle(modelPath, captionCue) ?? "";
                DrawTime(lastFrame);
            }
            ShowNotice("已读取 " + count + " 组中文台词");
        }

        private void UpdateLinkSummary(CubismModel live)
        {
            if (live == null || profile == null) return;
            var entry = live.RuleEntry;
            int count = entry == null || entry.Rules == null ? 0 : entry.Rules.Length;
            int timed = profile.States == null || profile.States.Timed == null ? 0 : profile.States.Timed.Count;
            ruleStats[0].Text = count.ToString();
            ruleStats[1].Text = timed.ToString();
            ruleStats[2].Text = profile.Zones.Count.ToString();
            int holds = count == 0 ? 0 : entry.Rules.Count(r => r != null && r.HoldActions != null);
            string description = count > 0 ? (live.Snapshot.Source == "fallback" ? "本地回退 " : "国服规则 ") + count + " 条" : "本地模型";
            linkSummary.Text = description + " · 限时 " + timed + " · 长按 " + holds + "\n" +
                model.Clips.Count + " 个动作及参数 · " + profile.Zones.Count + " 个触点\n" +
                "补全 " + live.LinkedFiles + " 个引用，缺少 " + live.MissingMotions.Count + " 个动作";
            tips.SetToolTip(linkSummary, live.Key + "  " + (entry == null ? "" : entry.Title) + "\n" +
                linkSummary.Text + "\n规则数按配置表统计，实际可用性取决于模型和手动绑定。");
        }

        private void BindProfile()
        {
            var live = model as CubismModel;
            UpdateLinkSummary(live);
            binding = true;
            clickSequence.Ensure(live, profile);
            surface.Profile = profile;
            surface.TargetsChanged();
            interact.Checked = !profile.DisableTouch;
            automatic.Checked = profile.AutoPlay;
            sound.Checked = !profile.Muted;
            delay.Value = profile.Delay;
            zones.Items.Clear();
            profile.BindAvailability();
            foreach (var zone in profile.Zones)
            {
                zones.Items.Add(zone);
            }
            if (zones.Items.Count > 0) zones.SelectedIndex = 0;
            clicks.Items.Clear();
            clicks.Items.Add("仅语音或沿用拖动动作");
            drags.Items.Clear();
            drags.Items.Add("自动按方向选择");
            foreach (var item in model.Clips) { clicks.Items.Add(item.Label); drags.Items.Add(item.Label); }
            foreach (var zone in profile.Zones)
                if (profile.SwitchFor(zone, model as CubismModel) != null && !clicks.Items.Contains(zone.Click)) clicks.Items.Add(zone.Click);
            binding = false;
            if (model.SpineEngine != null) model.SpineEngine.Attach(profile);
            SelectZone();
        }

        private void SelectZone()
        {
            SetDrawing(false);
            surface.SelectedZone = surface.EditMode ? Zone : null;
            draw.Enabled = clicks.Enabled = drags.Enabled = bindings.Enabled = Zone != null;
            if (Zone != null)
            {
                if (bindings.Items.Count == 0) bindings.Items.Add("自动匹配");
                ShowChoice(clicks, Zone.Click, "缺失");
                ShowChoice(drags, Zone.Drag, "缺失");
                ShowChoice(bindings, Zone.Cue, voices == null ? "未载入" : "缺失");
            }
            surface.Invalidate();
        }

        private void SyncEditMode()
        {
            bool editing = drawerOpen && editorPage == 0;
            if (editing == surface.EditMode) return;
            surface.CancelGesture();
            surface.EditMode = editing;
            SetDrawing(false);
            surface.SelectedZone = editing ? Zone : null;
            surface.Invalidate();
        }

        private void SetDrawing(bool enabled)
        {
            enabled = enabled && surface.EditMode && Zone != null;
            surface.Editing = enabled;
            if (enabled) outlines.Checked = true;
            surface.Cursor = enabled ? Cursors.SizeAll : Cursors.Hand;
            draw.Text = enabled ? "完成移动" : "移动触点";
        }

        private void ShowNotice(string message)
        {
            notice.Text = message;
            tips.SetToolTip(notice, message);
        }

        private void SaveProfile()
        {
            var live = model as CubismModel;
            if (live != null) live.Engine.Attach(profile);
            clickSequence.Ensure(model as CubismModel, profile);
            if (model.SpineEngine != null) model.SpineEngine.Attach(profile);
            string selected = Zone == null ? null : Zone.ZoneId;
            try
            {
                string message = "已合并其他窗口的修改";
                try
                {
                    if (!profile.Save(ProfilePath)) return;
                }
                catch (InteractionProfile.Conflict ex)
                {
                    profile = ReadProfile(model);
                    message = ex.Message + " 已重新载入配置。";
                }
                BindProfile();
                int index = profile.Zones.FindIndex(z => z.ZoneId == selected);
                if (index >= 0) zones.SelectedIndex = index;
                if (profile.Muted) StopVoice();
                ShowNotice(message);
            }
            catch (Exception ex) { ShowNotice("配置保存失败。 " + ex.Message); }
        }

        private async void FetchAudio(string source, bool refresh)
        {
            if (fetching) return;
            fetching = true;
            bool switching = Opening == OpeningMode.FormSwitch && once && !refresh;
            if (!switching) ShowNotice("正在匹配角色语音…");
            try
            {
                string previous = profile.AudioFolder;
                var result = await Task.Run(() =>
                {
                    var loaded = VoiceLibrary.Load(modelPath, source, previous, refresh);
                    VoiceSource.Subtitle(modelPath, "login");
                    return loaded;
                });
                if (IsDisposed || Disposing) return;
                voices = result;
                profile.AudioFolder = voices.Folder;
                library.Items.Clear();
                bindings.Items.Clear();
                bindings.Items.Add("自动匹配");
                foreach (string cue in voices.Files.Keys.OrderBy(c => c))
                {
                    library.Items.Add(cue);
                    bindings.Items.Add(cue);
                }
                UpdateOath();
                if (Zone == null) bindings.SelectedIndex = 0;
                else ShowChoice(bindings, Zone.Cue, "缺失");
                if (!switching || !once) ShowNotice("已载入 " + voices.Files.Count + " 条语音");
                if (refresh || !string.Equals(previous, voices.Folder, StringComparison.OrdinalIgnoreCase)) SaveProfile();
                if ((interacted || once) && !profile.Muted && !manualPreview && !touchVoiceStart.HasValue && voiceOffset==0)
                {
                    PrepareVoice(activeCue, false);
                    SyncVoice(playing && !dragging, true);
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed) ShowNotice(ex.Message + " 可在「语音与互动」导入。");
            }
            finally { fetching = false; }
            if (!IsDisposed && !refresh) PlayGreeting();
        }
    }
}
