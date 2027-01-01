using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    internal sealed class SkinFinderForm : Form
    {
        private readonly NameMapping names;
        private readonly WikiTags wiki;
        private readonly string input;
        private readonly LightComboBox sources = new LightComboBox();
        private readonly LightComboBox category = new LightComboBox();
        private readonly LightComboBox order = new LightComboBox();
        private readonly TableLayoutPanel header = new TableLayoutPanel();
        private readonly SearchField search;
        private readonly TextBox query = new TextBox();
        private readonly ListView list = new BufferedListView();
        private readonly SkinCardGrid cards;
        private readonly Button reset = UiTheme.MakeButton("重置筛选", false, 86, 30);
        private readonly Button view = UiTheme.MakeButton("列表视图", false, 88, 30);
        private List<SkinChoice> visible = new List<SkinChoice>();
        private readonly Label message = new Label();
        private readonly ToolTip messageTips = new ToolTip();
        private readonly TableLayoutPanel adbPanel = new TableLayoutPanel();
        private readonly TextBox adbLog = new TextBox();
        private readonly Button showLog = UiTheme.MakeButton("查看 ADB 日志", false, 116, 30);
        private string diagnosticLog;
        private readonly Label summary = new Label();
        private readonly CheckBox faces = new CheckBox();
        private readonly Button refresh = UiTheme.MakeButton("重新查找", false, 95, 30);
        private readonly Button browse = UiTheme.MakeButton("指定目录…", false, 100, 30);
        private readonly Button select = UiTheme.MakeButton("全选结果", false, 84, 30);
        private readonly Button clear = UiTheme.MakeButton("清空勾选", false, 84, 30);
        private readonly Button start = UiTheme.MakeButton("解包所选", true, 116, 30);
        private readonly HashSet<SkinChoice> picked = new HashSet<SkinChoice>();
        private readonly CancellationTokenSource cancel = new CancellationTokenSource();
        private List<SkinChoice> choices = new List<SkinChoice>();
        private string scanNote;
        private string dependencyNote;
        private int liveCount;
        private int dualCount;
        private bool loading;
        private bool updating;
        private List<ModelInfo> library=new List<ModelInfo>();
        private SkinTags tags=new SkinTags();
        public ModelInfo Existing {get;private set;}
        internal SkinSource LoadedSource { get; private set; }
        public void SetLibrary(List<ModelInfo> models,SkinTags data,bool dark)
        {
            library=models; tags=data;
            cards.Dark=dark;
            BackColor = dark ? UiTheme.Header : UiTheme.Bg;
            cards.BackColor = BackColor;
            header.BackColor = list.BackColor = dark ? PreviewTheme.Night : Color.White;
            ForeColor = list.ForeColor = summary.ForeColor = dark ? Color.AliceBlue : PreviewTheme.InkPrimary;
            message.ForeColor = dark ? Color.LightSteelBlue : PreviewTheme.InkSecondary;
            adbPanel.BackColor = adbLog.BackColor = header.BackColor;
            adbLog.ForeColor = list.ForeColor;
            sources.Dark = category.Dark = order.Dark = search.Dark = dark;
            Invalidate(true);
        }
        internal static ModelInfo FindExport(List<ModelInfo> models,SkinChoice c)
        {
            string kind=c.Type==SkinPairs.Label ? "l2d+" : c.Type=="Spine" ? "spine" : c.Type=="Live2D" ? "live2d" : "static";
            return models.FirstOrDefault(m=>m.Kind==kind && (m.Forms==null ?
                c.OtherForm==null && string.Equals(m.AssetName,c.Key,StringComparison.OrdinalIgnoreCase) :
                m.Forms.Any(f=>string.Equals(f.AssetName,c.Key,StringComparison.OrdinalIgnoreCase)) &&
                (c.OtherForm==null || m.Forms.Any(f=>string.Equals(f.AssetName,c.OtherForm,StringComparison.OrdinalIgnoreCase)))));
        }
        void PreviewChoice(SkinChoice c)
        {
            if(loading || c==null) return;
            var found=FindExport(library,c);
            if(found!=null && !found.Incomplete) { Existing=found; DialogResult=DialogResult.OK; return; }
            bool confirmed=MessageBox.Show(this,"仅解包并打开 "+c.FormNames+"？将写入当前输出目录，沿用主窗口的覆盖设置。其他勾选不会解包，关闭查找窗口后勾选将清空。","解包并预览",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)==DialogResult.OK;
            QueuePreview(c,confirmed);
        }
        void QueuePreview(SkinChoice c,bool confirmed)
        {
            if(!confirmed) return;
            Request=new SkinRequest { Source=(SkinSource)sources.SelectedItem, Files=c.Files, Faces=faces.Checked, OpenAfter=c };
            DialogResult=DialogResult.OK;
        }
        public SkinRequest Request { get; private set; }

        public SkinFinderForm(NameMapping names, string input, bool extractFaces)
            : this(names, input, extractFaces, false) { }

        public SkinFinderForm(NameMapping names, string input, bool extractFaces, bool liveOnly)
            : this(names, input, extractFaces, liveOnly, WikiTags.LoadDefault()) { }

        internal SkinFinderForm(NameMapping names, string input, bool extractFaces, bool liveOnly, WikiTags wiki)
        {
            AppBrand.ApplyWindowIcon(this);
            this.wiki = wiki;
            this.names = names;
            this.input = input;
            Text = "自动查找皮肤";
            Font = UiTheme.F(9F, FontStyle.Regular);
            BackColor = UiTheme.Bg;
            StartPosition = FormStartPosition.CenterParent;
            UiTheme.FitWindow(this, 1080, 704, 850, 500, false);
            sources.Font = category.Font = order.Font = Font;
            int controlHeight = Math.Max(category.Height, Px(30));
            int rowHeight = Math.Max(controlHeight, refresh.Height) + Px(10);
            ShowInTaskbar = false;
            MinimizeBox = false;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = PreviewTheme.Insets(this, 16, 12, 16, 10),
                RowCount = 5, ColumnCount = 1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 2 * rowHeight + 2 * Px(9) + Px(6), 0, rowHeight, rowHeight })
                layout.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
            layout.RowStyles.Insert(1, new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            header.Dock = DockStyle.Fill;
            header.Margin = PreviewTheme.Insets(this, 0, 0, 0, 6);
            header.Padding = PreviewTheme.Insets(this, 12, 9, 12, 9);
            header.BackColor = Color.White;
            header.ColumnCount = 1;
            header.RowCount = 2;
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            header.Paint += delegate(object sender, PaintEventArgs e) {
                int h = PreviewTheme.Px(header, 3);
                using (var edge = new Pen(sources.Dark ? PreviewTheme.NightEdge : PreviewTheme.BorderSubtle))
                    e.Graphics.DrawLine(edge, 0, header.Height - 1, header.Width, header.Height - 1);
                using (var accent = new SolidBrush(PreviewTheme.AccentLight))
                    e.Graphics.FillRectangle(accent, 0, header.Height - h, PreviewTheme.Px(header, 160), h);
            };
            layout.Controls.Add(header, 0, 0);

            sources.DropDownStyle = ComboBoxStyle.DropDownList;
            sources.DropDownWidth = Px(760);
            var locations = Row("来源", sources, refresh, browse);
            header.Controls.Add(locations, 0, 0);
            category.DropDownStyle = ComboBoxStyle.DropDownList;
            category.Items.AddRange(new object[] { "全部类型", "静态立绘", "动态立绘", "Live2D", SkinPairs.Label, "不完整", "所有版本" });
            category.Width = PreviewTheme.ComboWidth(category, 106);
            category.SelectedIndex = liveOnly ? 3 : 0;
            order.DropDownStyle = ComboBoxStyle.DropDownList;
            order.AccessibleName = "皮肤排序";
            order.Items.AddRange(new object[] { "按资源名", "商店档期" });
            order.SelectedIndex = 0;
            order.Width = PreviewTheme.ComboWidth(order, 106);
            messageTips.SetToolTip(order, "商店档期按售卖开始时间从新到旧排列，包含返场。没有日期的皮肤排在最后。");
            search = new SearchField(query, true) { Height = controlHeight };
            bool hasWiki = wiki.Available;
            query.AccessibleName = hasWiki ? "搜舰船、皮肤、资源名或 WIKI 词语，如折扇" : "搜索舰船、皮肤或资源名";
            messageTips.SetToolTip(query, hasWiki
                ? WikiTags.Caption + " · 输入角色信息中的任意片段，如「折扇」「魔王」。空格组合条件，如「黑紫 折扇」。\n精确查标签可输入「#黑紫」。"
                : query.AccessibleName);
            messageTips.SetToolTip(category, "同款优先显示动态版本，选“静态立绘”可单独导出图片，选“所有版本”可查看变体。");
            messageTips.SetToolTip(view, "切换卡片和列表，保留所有勾选");
            header.Controls.Add(Row("搜索", search, category, order, reset, view), 0, 1);
            messageTips.SetToolTip(reset, "清空搜索，恢复全部类型和默认排序，保留已勾选的皮肤");
            reset.Click += delegate {
                updating = true;
                try { query.Clear(); category.SelectedIndex = 0; order.SelectedIndex = 0; }
                finally { updating = false; }
                Filter();
                query.Focus();
            };

            var results = new Panel { Dock = DockStyle.Fill, Margin = PreviewTheme.Insets(this, 3, 4, 3, 0) };
            cards = new SkinCardGrid(picked) { Dock = DockStyle.Fill };
            cards.Open+=PreviewChoice;
            cards.Toggle += delegate(SkinChoice choice)
            {
                if (!picked.Add(choice)) picked.Remove(choice);
                UpdateTotal();
            };
            view.Click += delegate
            {
                bool showList = cards.Visible;
                cards.Visible = !showList;
                list.Visible = showList;
                view.Text = showList ? "卡片视图" : "列表视图";
                if (showList) PopulateRows();
                else cards.Invalidate();
            };
            results.Controls.Add(cards);
            list.Visible = false;

            list.Dock = DockStyle.Fill;
            list.View = View.Details;
            list.CheckBoxes = true;
            list.FullRowSelect = true;
            list.MultiSelect = false;
            list.HideSelection = false;
            list.BorderStyle = BorderStyle.None;
            list.Columns.Add("舰船 / 皮肤", Px(300));
            list.Columns.Add("资源名", Px(244));
            list.Columns.Add("类型", Px(132));
            list.Columns.Add("文件数", Px(69), HorizontalAlignment.Right);
            list.Columns.Add("含依赖大小", Px(98), HorizontalAlignment.Right);
            list.Resize += delegate { list.Columns[0].Width = Math.Max(Px(210), list.ClientSize.Width - Px(550) - SystemInformation.VerticalScrollBarWidth); };
            results.Controls.Add(list);
            BuildAdbPanel();
            layout.Controls.Add(adbPanel, 0, 1);
            layout.Controls.Add(results, 0, 2);
            message.ForeColor = UiTheme.Muted;
            message.TextAlign = ContentAlignment.MiddleLeft;
            message.AutoEllipsis = true;
            message.UseMnemonic = false;
            message.TextChanged += delegate { SetMessageTip(message.Text); };
            layout.Controls.Add(Row(null, message, showLog), 0, 3);
            message.Dock = DockStyle.Fill;
            summary.Dock = DockStyle.Fill;
            summary.TextAlign = ContentAlignment.MiddleLeft;
            summary.ForeColor = UiTheme.TextColor;
            faces.Text = "导出表情差分";
            faces.AutoSize = true;
            faces.Checked = extractFaces;
            var close = UiTheme.MakeButton("取消", false, 76, 30);
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;
            layout.Controls.Add(Row(null, summary, select, clear, faces, close, start), 0, 4);
            query.TextChanged += delegate { if (!updating) Filter(); };
            category.SelectedIndexChanged += delegate { if (!updating) Filter(); };
            order.SelectedIndexChanged += delegate { if (!updating) Filter(); };
            list.ItemChecked += delegate(object sender, ItemCheckedEventArgs e)
            {
                if (updating) return;
                var choice = e.Item.Tag as SkinChoice;
                if (choice == null) return;
                if (e.Item.Checked) picked.Add(choice);
                else picked.Remove(choice);
                UpdateTotal();
            };
            select.Click += delegate { picked.UnionWith(visible); SyncChecks(); };
            clear.Click += delegate { picked.Clear(); SyncChecks(); };
            sources.SelectedIndexChanged += async delegate {
                messageTips.SetToolTip(sources, sources.Text);
                if (!loading) await LoadSource();
            };
            refresh.Click += async delegate { await FindSources(null); };
            browse.Click += async delegate
            {
                using (var dialog = new FolderBrowserDialog { Description = "选择资源所在目录，自动搜索下级文件夹", ShowNewFolderButton = false })
                    if (dialog.ShowDialog(this) == DialogResult.OK) await FindSources(dialog.SelectedPath);
            };
            start.Click += delegate
            {
                if (picked.Count == 0 || loading) return;
                Request = new SkinRequest { Source = (SkinSource)sources.SelectedItem, Files = SelectedFiles(), Faces = faces.Checked };
                DialogResult = DialogResult.OK;
            };
            FormClosing += delegate { cancel.Cancel(); cards.SetSource(null); messageTips.Dispose(); };
            Shown += async delegate { MainForm.SetCue(query, query.AccessibleName); await FindSources(null); };
            UpdateTotal();
        }

        private void BuildAdbPanel()
        {
            adbPanel.Visible = showLog.Visible = false;
            adbPanel.Dock = DockStyle.Top;
            adbPanel.Height = Px(126);
            adbPanel.Margin = PreviewTheme.Insets(this, 0, 0, 0, 4);
            adbPanel.Padding = PreviewTheme.Insets(this, 12, 2, 8, 6);
            adbPanel.BackColor = adbLog.BackColor = Color.White;
            adbPanel.ColumnCount = 1;
            adbPanel.RowCount = 2;
            adbPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            adbPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(40)));
            adbPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            adbPanel.Paint += delegate(object sender, PaintEventArgs e) {
                using (var brush = new SolidBrush(PreviewTheme.Gold))
                    e.Graphics.FillRectangle(brush, 0, 0, PreviewTheme.Px(adbPanel, 3), adbPanel.Height);
            };
            var title = new Label { Text = "ADB 诊断日志", TextAlign = ContentAlignment.MiddleLeft,
                Font = UiTheme.F(9F, FontStyle.Bold) };
            var copy = UiTheme.MakeButton("复制日志", false, 80, 30);
            var hide = UiTheme.MakeButton("收起", false, 60, 30);
            adbPanel.Controls.Add(Row(null, title, copy, hide), 0, 0);
            adbLog.AccessibleName = title.Text;
            adbLog.Multiline = adbLog.ReadOnly = true;
            adbLog.ScrollBars = ScrollBars.Vertical;
            adbLog.BorderStyle = BorderStyle.None;
            adbLog.Font = new Font("Consolas", 9.5F);
            adbLog.ForeColor = PreviewTheme.InkPrimary;
            adbLog.Dock = DockStyle.Fill;
            adbLog.Margin = PreviewTheme.Insets(this, 4, 2, 0, 0);
            adbPanel.Controls.Add(adbLog, 0, 1);
            copy.Click += delegate {
                try { Clipboard.SetText(diagnosticLog); }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    messageTips.Show("剪贴板正忙，请稍后重试。", copy, 2000);
                }
            };
            hide.Click += delegate { adbPanel.Visible = false; showLog.Visible = true; };
            showLog.Click += delegate { showLog.Visible = false; adbPanel.Visible = true; };
        }

        private void SetMessageTip(string text)
        {
            messageTips.SetToolTip(message, string.IsNullOrEmpty(diagnosticLog) ? text : text + "\r\n\r\n" + diagnosticLog);
        }

        private void SetAdbLog(string log)
        {
            diagnosticLog = log;
            showLog.Visible = false;
            adbPanel.Visible = !string.IsNullOrEmpty(log);
            adbLog.Text = (log ?? "").Replace("\r\n", "\n").TrimEnd('\n').Replace("\n", "\r\n");
            if (adbPanel.Visible)
            {
                // Show the failing command immediately, even when adb.log follows it.
                int failure = adbLog.Text.LastIndexOf("failed to start daemon", StringComparison.OrdinalIgnoreCase);
                int end = failure < 0 ? -1 : adbLog.Text.IndexOf('\r', failure);
                adbLog.Select(end < 0 ? adbLog.TextLength : end, 0);
                adbLog.ScrollToCaret();
            }
            SetMessageTip(message.Text);
        }

        private int Px(int dip) { return PreviewTheme.Px(this, dip); }

        private Control Row(string label, Control main, params Control[] controls)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, Margin = Padding.Empty,
                ColumnCount = controls.Length + (label == null ? 1 : 2) };
            if (label != null)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Math.Max(Px(44), TextRenderer.MeasureText(label, Font).Width + Px(14))));
                row.Controls.Add(new Label { Text = label, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill });
            }
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            main.Dock = main is Label ? DockStyle.Fill : DockStyle.None;
            if (!(main is Label)) main.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            main.Margin = PreviewTheme.Insets(this, 3, 0, 6, 0);
            row.Controls.Add(main);
            foreach (var control in controls)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                if (control is Button) control.Height = Math.Max(category.Height, Px(30));
                control.Anchor = AnchorStyles.Left;
                control.Margin = PreviewTheme.Insets(this, 6, 0, 2, 0);
                row.Controls.Add(control);
            }
            return row;
        }

        private void SetLoading(bool value)
        {
            loading = value;
            sources.Enabled = browse.Enabled = refresh.Enabled = query.Enabled = category.Enabled = order.Enabled = list.Enabled =
                cards.Enabled = view.Enabled = !value;
            if (value)
            {
                cards.SetSource(null);
                picked.Clear();
                choices.Clear();
                liveCount = 0;
                dualCount = 0;
                Filter();
            }
            UpdateTotal();
        }

        private async Task FindSources(string selected)
        {
            SetAdbLog(null);
            scanNote = "";
            SetLoading(true);
            sources.Items.Clear();
            message.Text = selected == null ? "正在查找 MuMu、已连接的安卓设备和电脑上的皮肤目录…" : "正在查找 " + selected;
            var notes = new List<string>();
            string log = null;
            var token = cancel.Token;
            try
            {
                var result = await Task.Run(delegate
                {
                    var found = new List<SkinSource>();
                    if (selected == null)
                    {
                        try { found.AddRange(AndroidBridge.FindWithDiagnostics(null, token, notes, out log)); }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) { notes.Add("安卓设备：" + ex.Message); }
                    }
                    found.AddRange(SkinSource.Local(input, selected, token));
                    return found;
                });
                if (token.IsCancellationRequested) return;
                ShowSources(selected, result, notes, log);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { if (!token.IsCancellationRequested) message.Text = ex.Message; }
            finally { if (!token.IsCancellationRequested) SetLoading(false); }
            if (!token.IsCancellationRequested && sources.SelectedItem != null) await LoadSource();
        }

        private void ShowSources(string selected, List<SkinSource> result, List<string> notes, string log)
        {
            sources.Items.AddRange(result.ToArray());
            sources.DropDownWidth = Math.Min(Screen.FromControl(this).WorkingArea.Width,
                Math.Max(sources.Width, PreviewTheme.ComboWidth(sources, 760)));
            if (selected == null && !result.Any(s => s.Remote))
            {
                scanNote = string.Join("  ", notes).Replace("\r", "").Replace("\n", "  ");
                SetAdbLog(string.IsNullOrEmpty(log) ? string.Join(Environment.NewLine, notes) : log);
            }
            if (result.Count > 0) sources.SelectedIndex = 0;
            else message.Text = WithScanNote("未找到皮肤目录。可用“指定目录”选择游戏资源的上级文件夹。");
        }

        private string WithScanNote(string text)
        {
            return string.IsNullOrEmpty(scanNote) ? text : scanNote + "  " + text;
        }

        private async Task LoadSource()
        {
            var source = sources.SelectedItem as SkinSource;
            if (source == null) return;
            SetLoading(true);
            message.Text = "正在查找皮肤并核对资源依赖…";
            var token = cancel.Token;
            try
            {
                var found = await Task.Run(() => source.Read(names, token));
                if (token.IsCancellationRequested) return;
                choices = found;
                foreach(var c in choices.SelectMany(x => x.Versions()))
                {
                    wiki.FillFinderName(c);
                    var exported=FindExport(library,c);
                    bool partial = exported == null && c.IsDual && library.Any(c.HasOneForm);
                    c.State=exported==null ? (partial?"不完整":"未解包") : exported.Incomplete?"不完整":"已解包";
                }
                cards.SetSource(source);
                LoadedSource = source;
                dependencyNote = source.HasManifest ? "" : "未读取到依赖清单，按文件名匹配。";
                dualCount = choices.Count(c => c.IsDual);
                liveCount = choices.Count(c => c.Type == "Live2D" || c.Type == SkinPairs.Label);
                if (choices.Count == 0) message.Text = WithScanNote("目录中没有可识别的皮肤包，请检查游戏资源是否已下载。");
                Filter();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!token.IsCancellationRequested) message.Text = WithScanNote("读取资源失败：" + ex.Message); }
            finally
            {
                if (!token.IsCancellationRequested)
                {
                    SetLoading(false);
                    query.Focus();
                }
            }
        }

        private void SyncChecks()
        {
            cards.Invalidate();
            if (list.Visible)
            {
                updating = true;
                list.BeginUpdate();
                try
                {
                    foreach (ListViewItem item in list.Items)
                        item.Checked = picked.Contains((SkinChoice)item.Tag);
                }
                finally { list.EndUpdate(); updating = false; }
            }
            UpdateTotal();
        }

        private void PopulateRows()
        {
            updating = true;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                foreach (var choice in visible)
                {
                    var item = new ListViewItem(new[] { string.IsNullOrEmpty(choice.Display) ? choice.Key : choice.Display,
                        choice.FormNames, choice.CardType, choice.Files.Count.ToString(), ModelScanner.FormatSize(choice.Size) });
                    item.Tag = choice;
                    item.Checked = picked.Contains(choice);
                    list.Items.Add(item);
                }
            }
            finally { list.EndUpdate(); updating = false; }
        }

        internal void OnlyIncomplete() { category.SelectedIndex=category.Items.IndexOf("不完整"); }
        private void Filter()
        {
            string text = query.Text.Trim();
            string kind = category.SelectedIndex == 0 ? "" : category.Text;
            var words = wiki.FinderTerms(text).ToArray();
            var roles = words.Select(wiki.FindTag).ToArray();
            int tagHits = 0;
            bool allVersions = kind == "所有版本";
            string type = allVersions || kind == "不完整" ? "" : kind;
            visible = new List<SkinChoice>();
            foreach (var main in choices)
            {
                foreach (var c in main.Versions())
                {
                    if (kind == "不完整" && c.State != kind) continue;
                    if (!c.Matches(type, "")) continue;
                    var role = words.Length>0 ? wiki.FinderRole(c) : null;
                    bool matched = true, usedTag = false;
                    for (int i = 0; i < words.Length; i++)
                    {
                        string word = words[i];
                        if (role != null && roles[i] != null && roles[i].Contains(role))
                        {
                            usedTag = true;
                            continue;
                        }
                        if (!word.StartsWith("#",StringComparison.Ordinal) && (c.Matches(type, word) || wiki.MatchesName(c, role, word) ||
                            (tags != null && tags.Available && tags.Get(c.Key).Any(t => t.Contains(word))))) continue;
                        matched = false;
                        break;
                    }
                    if (!matched) continue;
                    if (usedTag) tagHits++;
                    visible.Add(c);
                    if (!allVersions) break;
                }
            }
            if (order.SelectedIndex == 1 && visible.Count > 1)
            {
                var catalog = tags != null && tags.Available ? tags : SkinTags.Load(null);
                visible = visible.OrderByDescending(c => catalog.Date(c.Key), StringComparer.Ordinal).ToList();
            }
            cards.SetItems(visible);
            if (list.Visible) PopulateRows();
            if (sources.SelectedItem != null && (!loading || choices.Count > 0))
            {
                string hint = allVersions ? "已展开同款变体。" :
                    "同款已合并，可选“所有版本”展开。";
                if (tagHits > 0)
                    hint = WikiTags.Caption + " 匹配 " + tagHits + " 项。 " +
                        (words.Contains("黑子") ? "“黑子”也会查找发色“黑紫”。 " : "") + hint;
                if (visible.Count == 0)
                    hint = category.Text == SkinPairs.Label && dualCount == 0
                        ? "此来源中没有配齐的双形态，请检查两边的资源包是否都已下载。"
                        : wiki.Available ? "当前来源和类型中无匹配。请检查皮肤包是否已下载，或切回全部类型、缩短关键词。" : "请清空搜索框或切换类型。";
                if (liveCount == 0 && type == "Live2D")
                    hint = "当前来源没有 Live2D 原包，请切换到含 live2d 的游戏目录。";
                if (choices.Count == 0)
                    hint = "目录中没有可识别的皮肤包，请检查游戏资源是否已下载。";
                message.Text = WithScanNote(dependencyNote + hint);
                if (visible.Count > 0)
                {
                    SetMessageTip(message.Text + "\nLive2D " + liveCount + " 款，双形态 " + dualCount + " 组。");
                }
            }
            UpdateTotal();
        }

        private List<BundleFile> SelectedFiles()
        {
            return picked.SelectMany(c => c.Files).Distinct().ToList();
        }

        private void UpdateTotal()
        {
            var files = SelectedFiles();
            int hidden = picked.Count == 0 ? 0 : picked.Count - visible.Count(picked.Contains);
            string size = ModelScanner.FormatSize(files.Sum(f => f.Bytes));
            summary.Text = hidden > 0
                ? string.Format("已选 {0} 项（含隐藏 {1} 项） · {2}", picked.Count, hidden, size)
                : string.Format("显示 {0} 项   ·   已选 {1} 项   ·   {2}", visible.Count, picked.Count, size);
            reset.Enabled = !loading && (query.Text.Length > 0 || category.SelectedIndex > 0 || order.SelectedIndex > 0);
            messageTips.SetToolTip(summary, "已选资源共 " + files.Count + " 个文件，包含依赖及其他筛选下的勾选项");
            select.Enabled = !loading && visible.Count > 0;
            clear.Enabled = start.Enabled = !loading && files.Count > 0;
        }
    }
}
