using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    internal static class UiTheme
    {
        public static readonly Color Bg = Color.FromArgb(239, 244, 250);
        public static readonly Color Card = Color.White;
        public static readonly Color Accent = Color.FromArgb(28, 102, 218);
        public static readonly Color AccentDark = Color.FromArgb(29, 78, 216);
        public static readonly Color AccentDown = Color.FromArgb(30, 64, 175);
        public static readonly Color TextColor = Color.FromArgb(22, 43, 68);
        public static readonly Color Muted = Color.FromArgb(83, 104, 130);
        public static readonly Color Border = Color.FromArgb(203, 216, 231);
        public static readonly Color Header = Color.FromArgb(12, 32, 58);
        public static readonly Color LogBg = Color.FromArgb(15, 23, 42);
        public static readonly Color LogText = Color.FromArgb(203, 213, 225);
        public const string FontName = "Microsoft YaHei UI";

        public static Font F(float size, FontStyle style)
        {
            return new Font(FontName, size, style, GraphicsUnit.Point);
        }

        // WindowWidth and WindowHeight are saved client pixels, not design units.
        internal static void FitWindow(Form form, int width, int height, int minWidth, int minHeight, bool restored)
        {
            form.AutoScaleMode = AutoScaleMode.None;
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size minimum = new Size(PreviewTheme.Px(form, minWidth), PreviewTheme.Px(form, minHeight));
            Size desired = restored ? new Size(width, height) :
                new Size(PreviewTheme.Px(form, width), PreviewTheme.Px(form, height));
            // Resolve the non-client frame after applying FixedDialog / Sizable.
            form.ClientSize = new Size(Math.Min(area.Width, Math.Max(minimum.Width, desired.Width)),
                Math.Min(area.Height, Math.Max(minimum.Height, desired.Height)));
            Size frame = form.Size - form.ClientSize;
            form.MinimumSize = new Size(Math.Min(area.Width, minimum.Width + frame.Width),
                Math.Min(area.Height, minimum.Height + frame.Height));
            form.Size = new Size(Math.Min(area.Width, form.Width), Math.Min(area.Height, form.Height));
            if (minimum.Width + frame.Width > area.Width || minimum.Height + frame.Height > area.Height)
            {
                // Adding scrollbars before handle creation makes WinForms grow the outer window.
                form.Load += delegate {
                    form.AutoScroll = true;
                    form.AutoScrollMinSize = minimum;
                };
            }
        }

        internal static void FitButton(Button button, int widthDip, int heightDip)
        {
            button.Size = new Size(Math.Max(PreviewTheme.Px(button, widthDip),
                PreviewTheme.TextWidth(button, button.Text) + PreviewTheme.Px(button, 24)),
                Math.Max(button.Font.Height + PreviewTheme.Px(button, 6), PreviewTheme.Px(button, heightDip)));
        }

        public static Button MakeButton(string text, bool primary, int width, int height)
        {
            Button b = new ThemedButton { Primary = primary };
            b.Text = text;
            b.AutoSize = false;
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.BackColor = primary ? Accent : Card;
            b.ForeColor = primary ? Color.White : TextColor;
            b.Font = F(9F, primary ? FontStyle.Bold : FontStyle.Regular);
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = Border;
            b.FlatAppearance.MouseOverBackColor = primary ? AccentDark : Color.FromArgb(241, 245, 249);
            b.FlatAppearance.MouseDownBackColor = primary ? AccentDown : Color.FromArgb(226, 232, 240);
            b.Cursor = Cursors.Hand;
            b.TextAlign = ContentAlignment.MiddleCenter;
            FitButton(b, width, height);
            b.Margin = PreviewTheme.Insets(b, 4, 0, 0, 0);
            return b;
        }

        public static Button MakeHeaderButton(string text)
        {
            Button b = MakeButton(text, false, 82, 33);
            b.Margin = PreviewTheme.Insets(b, 8, 0, 0, 0);
            return b;
        }

    }

    internal sealed class ThemedButton : Button
    {
        private readonly StateTransition transition;
        internal bool Primary, Danger, Pill;
        internal float Reveal = 1;
        private bool hover, pressed, chosen;

        internal bool Chosen
        {
            get { return chosen; }
            set { chosen = value; Sync(); }
        }

        public ThemedButton()
        {
            SetStyle(PreviewTheme.PaintStyles, true);
            transition = new StateTransition(this);
        }

        private void Sync()
        {
            transition.Set(Enabled && (hover || (Focused && ShowFocusCues)), chosen || (Enabled && pressed));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Sync(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Sync(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Sync(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { pressed = false; Sync(); } }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Sync(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Sync(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Sync(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 3 || Height < 3) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var banner = Parent == null ? null : Parent.Parent as AppBanner;
            Color bg = Parent == null ? Color.White : Parent.BackColor;
            if (banner != null)
            {
                var state = g.Save();
                g.TranslateTransform(-Parent.Left - Left, -Parent.Top - Top);
                using (var background = new PaintEventArgs(g, banner.ClientRectangle))
                    InvokePaintBackground(banner, background);
                g.Restore(state);
            }
            else g.Clear(bg);
            bool dark = banner != null ? banner.Dark : bg.GetBrightness() < .4f;
            float hot = transition.Hot, active = transition.Active;
            Color fill = dark ? PreviewTheme.NightField : PreviewTheme.CaptionBg;
            Color edge = dark ? PreviewTheme.NightEdge : PreviewTheme.BorderSubtle;
            Color ink = dark ? Color.AliceBlue : Color.FromArgb(27, 53, 84);
            if (Danger)
            {
                ink = dark ? Color.LightPink : PreviewTheme.Danger;
                fill = dark ? Color.FromArgb(67, 40, 60) : PreviewTheme.DangerBg;
                edge = dark ? Color.FromArgb(124, 66, 85) : Color.FromArgb(245, 198, 207);
                fill = PreviewTheme.LerpColor(fill, ink, .13f * hot + .15f * active);
            }
            else if (Primary)
            {
                fill = PreviewTheme.LerpColor(PreviewTheme.Accent, UiTheme.AccentDown, hot * .24f + active * .42f);
                ink = Color.White;
            }
            else
            {
                fill = PreviewTheme.LerpColor(fill, dark ? PreviewTheme.NightHover : PreviewTheme.AccentSoft, hot);
                fill = PreviewTheme.LerpColor(fill, Pill ? PreviewTheme.Accent :
                    (dark ? UiTheme.Accent : PreviewTheme.AccentBorder), active);
                edge = PreviewTheme.LerpColor(edge, PreviewTheme.Accent, Math.Max(hot * .6f, active));
                if (Pill) ink = PreviewTheme.LerpColor(ink, Color.White, active);
            }
            Color end = Primary ? PreviewTheme.LerpColor(PreviewTheme.AccentLight, fill, .4f * active + .1f * hot) : fill;
            if (!Enabled && !chosen)
            {
                ink = PreviewTheme.InkMuted;
                fill = end = dark ? PreviewTheme.NightField : Color.FromArgb(239, 243, 248);
                edge = dark ? PreviewTheme.NightEdge : PreviewTheme.BorderMid;
            }
            using (var path = PreviewTheme.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1),
                Primary || Pill ? Height / 2 : PreviewTheme.Px(this, 8)))
            using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle, fill, end, 15f))
            using (var pen = new Pen(edge))
            {
                g.FillPath(brush, path);
                if (!Primary || !Enabled) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ink,
                TextFormatFlags.HorizontalCenter | PreviewTheme.LabelFlags);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4), ink, fill);
            if (Reveal < 1)
                using (Brush cover = new SolidBrush(Color.FromArgb((int)(255 * (1 - Reveal)), bg)))
                    g.FillRectangle(cover, ClientRectangle);
        }
    }

    internal sealed class AppBanner : TableLayoutPanel
    {
        internal bool Dark;
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (Width < 1 || Height < 1) return;
            using (var wash = new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle,
                Dark ? Color.FromArgb(19, 32, 51) : Color.White,
                Dark ? PreviewTheme.Night : Color.FromArgb(240, 247, 255), 0f))
                g.FillRectangle(wash, ClientRectangle);
            using (var line = new Pen(Dark ? Color.FromArgb(40, 66, 102) : Color.FromArgb(204, 222, 240)))
                g.DrawLine(line, 0, Height - 1, Width, Height - 1);
            int h = PreviewTheme.Px(this, 3);
            using (var accent = new SolidBrush(Dark ? Color.FromArgb(76, 168, 255) : PreviewTheme.AccentLight))
                g.FillRectangle(accent, 0, Height - h, PreviewTheme.Px(this, 210), h);
            AppBrand.DrawGiantAnchor(g, PreviewTheme.Px(this, 34), Height / 2f, PreviewTheme.Px(this, 40), Dark);
        }
    }

    public sealed partial class MainForm : Form
    {
        private readonly AppConfig _config;
        private NameMapping _nameMap;
        private readonly ConcurrentQueue<Action> _uiQueue = new ConcurrentQueue<Action>();
        private int _drainPending;
        private readonly ToolTip _tip = new ToolTip();
        private readonly List<ModelInfo> _allModels = new List<ModelInfo>();
        private bool _busy;
        private bool _scanning;
        private bool _deleting;
        private string _libraryRoot;
        private readonly Panel footer = new Panel();
        private StateTransition batchTransition;
        private readonly Button _btnDelete = UiTheme.MakeButton("删除已解包", false, 102, 28);
        private bool _updatingList;
        private bool _draining;
        private bool _closing;
        private ModelInfo _selectedModel;
        private Extractor _extractor;

        private TextBox _txtInput;
        private TextBox _txtOutput;
        private TextBox _txtSearch;
        private TextBox _txtLog;
        private ComboBox _cboScope;
        private ComboBox _cboGroup;
        private CheckBox _chkFaces;
        private CheckBox _chkSearchByName;
        private CheckBox _chkOverwrite;
        private CheckBox _chkBezier;
        private CheckBox _chkAnimationClip;
        private Button _btnStart;
        private Button _btnCancel;
        private Button _btnChooseFile;
        private Button _btnChooseFolder;
        private Button _btnBrowseOutput;
        private Button _btnOpenOutput;
        private Button _btnRefresh;
        private Button _btnPreview;
        private readonly ComboBox _variant = new LightComboBox();
        private Button _btnOpenModelFolder;
        private Button _btnCopyJson;
        private Button _btnFind;
        private Button _btnSettings;
        private Button _btnHelp;
        private Label _lblStatus;
        private Label _lblModelCount;
        private Label _lblDetailName;
        private Label _lblDetailMapping;
        private Label _lblDetailPath;
        private Label _lblDetailInfo;
        private Label _lblThumbCaption;
        private PictureBox _picTexture;
        private ListView _lvModels;
        private ProgressBar _progress;
        private SplitContainer _split;
        private readonly ComboBox _typeFilter = new LightComboBox();
        private readonly Label _emptyList = new Label();
        private readonly Button _logToggle = UiTheme.MakeButton("运行日志  ▴", false, 108, 28);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        private const int EM_SETCUEBANNER = 0x1501;

        // GalleryKind is persisted by ID. Migrate the former plus filter to dual and keep retired IDs vacant.
        private static readonly string[] GalleryKinds = { "全部类型", null, "Live2D", "动态立绘", "静态立绘", "表情差分", null, null, SkinPairs.Label };

        public MainForm(AppConfig config)
        {
            _config = config ?? new AppConfig();
            _nameMap = NameMapping.Load(AppPaths.NamesJsonPath);
            SuspendLayout();
            InitializeForm();
            BuildUi();
            LoadConfigToUi();
            ShowManual(false);
            if (_config.GalleryDark) ThemeGallery();
            int kind = _config.GalleryKind == 1 ? 8 : _config.GalleryKind;
            if (kind >= 0 && kind < GalleryKinds.Length && GalleryKinds[kind] != null)
                _typeFilter.SelectedItem = GalleryKinds[kind];
            _txtSearch.Text=_config.GalleryQuery ?? "";
            _split.Panel2Collapsed=_config.GalleryCollapsed;
            Disposed+=delegate { galleryCancel.Cancel(); };
            _txtOutput.TextChanged += delegate
            {
                if (_libraryRoot == null) return;
                LeaveImageRole();
                _libraryRoot = null;
                restorePath=restoreTop=null;
                _allModels.Clear();
                gallery.SetLibrary(_allModels);
                PopulateModelList();
                _lblStatus.Text = "输出目录已更改，按回车或点击刷新加载皮肤库";
            };
            _txtOutput.KeyDown += async delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                if (!_busy && !_scanning) await RefreshModelsAsync();
            };
            ResumeLayout(true);
            _tip.AutoPopDelay = 9000;
            _tip.InitialDelay = 300;
            _tip.ReshowDelay = 100;
            _tip.ShowAlways = true;
        }

        private void InitializeForm()
        {
            Text = "碧蓝立绘工坊";
            BackColor = UiTheme.Bg;
            Font = UiTheme.F(9F, FontStyle.Regular);
            DoubleBuffered = true;
            StartPosition = FormStartPosition.CenterScreen;
            UiTheme.FitWindow(this, _config.WindowWidth, _config.WindowHeight, 960, 645, true);
            AppBrand.ApplyWindowIcon(this);
        }

        private void BuildUi()
        {
            TableLayoutPanel root = shell = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = UiTheme.Bg;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.Margin = new Padding(0);
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 58)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 40)));

            TableLayoutPanel content = body = new TableLayoutPanel();
            content.Dock = DockStyle.Fill;
            content.BackColor = UiTheme.Bg;
            content.ColumnCount = 1;
            content.RowCount = 2;
            content.Padding = PreviewTheme.Insets(this, 14, 12, 14, 10);
            content.Margin = Padding.Empty;
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            Control input = BuildInputGroup();
            input.Margin = PreviewTheme.Insets(this, 0, 0, 0, 12);
            content.Controls.Add(input, 0, 0);

            _split = new SplitContainer();
            _split.Dock = DockStyle.Fill;
            _split.Orientation = Orientation.Vertical;
            _split.SplitterWidth = PreviewTheme.Px(this, 12);
            _split.BackColor = UiTheme.Bg;
            _split.Margin = Padding.Empty;
            _split.Panel1.BackColor = UiTheme.Card;
            _split.Panel2.BackColor = UiTheme.Card;
            _split.Panel1.Controls.Add(BuildLeftModelsPanel());
            _split.Panel2.Controls.Add(BuildDetailsPanel());
            content.Controls.Add(_split, 0, 1);

            root.Controls.Add(BuildHeader(), 0, 0);
            root.Controls.Add(content, 0, 1);
            root.Controls.Add(BuildStatusPanel(), 0, 2);
            Controls.Add(root);
            EnableFileDrop(root);

            _tip.SetToolTip(_txtInput, "\u53EF\u4EE5\u662F\u5355\u4E2A\u8D44\u6E90\u5305\u6587\u4EF6\u3001AssetBundles \u6587\u4EF6\u5939\uFF0C\u6216 APK / ZIP \u538B\u7F29\u5305\u3002\u652F\u6301\u62D6\u62FD\u3002");
            _tip.SetToolTip(_txtOutput, "\u89E3\u5305\u540E\u7684 Live2D\u3001\u52A8\u6001\u7ACB\u7ED8\u4E0E\u9759\u6001\u7ACB\u7ED8\u4F1A\u4FDD\u5B58\u5230\u8FD9\u4E2A\u76EE\u5F55\uFF08Live2DOutput / SpineOutput / PaintingOutput\uFF09\u3002");
            _tip.SetToolTip(_cboScope, "选整个 AssetBundles 可批量导出全部皮肤。选择分类目录可单独导出该类。");
            _tip.SetToolTip(_chkFaces, "从 paintingface 读取表情，逐张合成完整立绘。每张图片会占用额外磁盘空间。");
            _tip.SetToolTip(_cboGroup, "\u51B3\u5B9A\u6BCF\u4E2A\u6A21\u578B\u5BFC\u51FA\u5230\u54EA\u4E2A\u5B50\u6587\u4EF6\u5939\uFF1A\n\u6309\u6A21\u578B\u540D\uFF1A\u6700\u6E05\u6670\uFF08\u63A8\u8350\uFF09\n\u6309\u5BB9\u5668\u8DEF\u5F84\uFF1A\u6309\u8D44\u6E90\u5305\u5185\u90E8\u8DEF\u5F84\u5206\u7EC4\n\u6309\u6E90\u6587\u4EF6\u540D\uFF1A\u6309\u8D44\u6E90\u5305\u6587\u4EF6\u540D\u5206\u7EC4");
            _tip.SetToolTip(_chkSearchByName, "\u8BA9\u89E3\u5305\u5668\u6309\u6587\u4EF6\u540D\u67E5\u627E\u540C\u4E00\u4E2A Live2D \u6A21\u578B\u7684\u5173\u8054\u8D44\u6E90\u3002\n\u9002\u5408\u5BB9\u5668\u540D\u88AB\u6DF7\u6DC6\u6216\u5355\u4E2A\u6587\u4EF6\u5305\u542B\u5B8C\u6574\u6A21\u578B\u7684\u60C5\u51B5\u3002");
            _tip.SetToolTip(_chkOverwrite, "\u5141\u8BB8\u8986\u76D6\u8F93\u51FA\u76EE\u5F55\u4E2D\u5DF2\u7ECF\u5B58\u5728\u7684\u540C\u540D\u6587\u4EF6\u3002\n\u4E0D\u52FE\u9009\u65F6\uFF0C\u91CD\u590D\u89E3\u5305\u53EF\u80FD\u8DF3\u8FC7\u5DF2\u5B58\u5728\u6587\u4EF6\u3002");
            _tip.SetToolTip(_chkBezier, "\u628A\u52A8\u4F5C\u7247\u6BB5\u4E2D\u7684 Linear \u6BB5\u6309 B\u00E9zier \u6BB5\u5BFC\u51FA\u3002\n\u5982\u679C\u5BFC\u51FA\u7684\u52A8\u4F5C\u770B\u8D77\u6765\u5361\u987F\u6216\u4E0D\u987A\u6ED1\u53EF\u4EE5\u6253\u5F00\u3002");
            _tip.SetToolTip(_chkAnimationClip, "\u6539\u4ECE AnimationClip \u5BFC\u51FA\u52A8\u4F5C\u3002\n\u5982\u679C\u9ED8\u8BA4\u65B9\u5F0F\u5BFC\u51FA\u7684\u52A8\u4F5C\u7F3A\u5931\u6216\u5F02\u5E38\u53EF\u4EE5\u5C1D\u8BD5\u3002");

            _tip.SetToolTip(_btnCopyJson, "复制所选图片、骨架或模型文件的完整路径。");
        }

        private Control BuildHeader()
        {
            var header = new AppBanner { Dock = DockStyle.Fill, Margin = Padding.Empty,
                BackColor = Color.White, ColumnCount = 2, RowCount = 1, Padding = PreviewTheme.Insets(this, 62, 0, 18, 0) };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var title = new Label { Text = "碧蓝立绘工坊", ForeColor = PreviewTheme.InkPrimary,
                BackColor = Color.Transparent, Font = UiTheme.F(13.5f, FontStyle.Bold), Dock = DockStyle.Top,
                TextAlign = ContentAlignment.BottomLeft, Height = PreviewTheme.Px(this, 30), Margin = Padding.Empty };
            var subtitle = new Label { Text = "Live2D · Spine · 立绘鉴赏", ForeColor = PreviewTheme.InkSecondary,
                BackColor = Color.Transparent, Font = UiTheme.F(8.5f, FontStyle.Regular), Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.TopLeft, Padding = PreviewTheme.Insets(this, 1, 1, 0, 0), Margin = Padding.Empty };
            var brand = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty };
            brand.Controls.Add(subtitle);
            brand.Controls.Add(title);
            header.Dark = _config.GalleryDark;
            header.BackColorChanged += delegate {
                title.ForeColor = header.Dark ? Color.White : PreviewTheme.InkPrimary;
                subtitle.ForeColor = header.Dark ? Color.LightSteelBlue : PreviewTheme.InkSecondary;
                header.Invalidate(true);
            };
            var right = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right,
                Margin = Padding.Empty, BackColor = Color.Transparent, WrapContents = false };
            _btnFind = UiTheme.MakeButton("自动查找皮肤", true, 118, 33);
            _btnSettings = UiTheme.MakeHeaderButton("设置");
            _btnHelp = UiTheme.MakeHeaderButton("使用说明");
            _btnFind.Margin = new Padding(0);
            _btnFind.Click += BtnFind_Click;
            _btnSettings.Click += BtnSettings_Click;
            _btnHelp.Click += BtnHelp_Click;
            UiTheme.FitButton(manualButton, 110, 33);
            manualButton.Click += delegate(object sender, EventArgs e) {
                var pointer = e as MouseEventArgs;
                if (pointer == null || pointer.X < manualButton.Width - PreviewTheme.Px(manualButton, 32))
                {
                    ShowManual(!manualOpen);
                    return;
                }
                ShowManualMenu();
            };
            manualButton.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; ShowManualMenu(); }
            };
            _tip.SetToolTip(manualButton, "选择本地资源、调整解包选项，或直接拖入文件");
            _tip.SetToolTip(_btnFind, "从模拟器或本地目录查找皮肤，按需勾选解包");
            right.Controls.AddRange(new Control[] { _btnFind, manualButton, _btnSettings, _btnHelp });
            header.Controls.Add(brand, 0, 0);
            header.Controls.Add(right, 1, 0);
            return header;
        }

        internal static Panel Field(TextBox box, bool search)
        {
            return new SearchField(box, search) { Height = PreviewTheme.Px(box, 30),
                Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = PreviewTheme.Insets(box, 0, 0, 6, 0) };
        }

        private readonly Button manualButton = UiTheme.MakeHeaderButton("手动解包 ▾");
        private TableLayoutPanel inputRows;
        private bool manualOpen;

        private void ShowManualMenu()
        {
            var menu = GalleryMenu();
            menu.Items.Add(manualOpen ? "收起选项" : "展开解包选项", null, delegate { ShowManual(!manualOpen); });
            menu.Items.Add("选择文件…", null, BtnChooseFile_Click).Enabled = !_busy;
            menu.Items.Add("选择文件夹…", null, BtnChooseFolder_Click).Enabled = !_busy;
            menu.Show(manualButton, new Point(0, manualButton.Height));
        }

        private void ShowManual(bool open)
        {
            manualOpen = open;
            manualButton.Text = open ? "收起选项 ▴" : "手动解包 ▾";
            body.SuspendLayout();
            inputRows.SuspendLayout();
            foreach (Control control in inputRows.Controls)
                if (inputRows.GetRow(control) > 0) control.Visible = open;
            inputRows.RowStyles[1].Height = open ? inputRows.RowStyles[0].Height : 0;
            var panel = inputRows.Parent;
            float row = inputRows.RowStyles[0].Height;
            float height = panel.Margin.Vertical + panel.Padding.Vertical + row;
            if (open) height += row + Math.Max(row, _btnStart.Height + _btnStart.Margin.Vertical);
            if (full) inputHeight = height;
            else body.RowStyles[0].Height = height;
            inputRows.ResumeLayout(true);
            body.ResumeLayout(true);
        }

        private Control BuildInputGroup()
        {
            var g = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty,
                Padding = PreviewTheme.Insets(this, 16, 8, 16, 6), BackColor = UiTheme.Card };
            TableLayoutPanel t = inputRows = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.BackColor = UiTheme.Card;
            t.Font = UiTheme.F(9F, FontStyle.Regular);
            t.ColumnCount = 3;
            t.RowCount = 3;
            t.Margin = new Padding(0);
            t.Padding = new Padding(0);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, PreviewTheme.Px(this, 78)));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 37)));
            foreach (int height in new[] { 36, 38, 40 })
                t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, height)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 37)));
            foreach (int height in new[] { 36, 38, 40 })
                t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, height)));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            Label l1 = new Label();
            l1.Text = "\u8D44\u6E90\u6765\u6E90";
            l1.TextAlign = ContentAlignment.MiddleLeft;
            l1.Dock = DockStyle.Fill;
            l1.Margin = new Padding(0);
            l1.ForeColor = UiTheme.TextColor;
            _txtInput = new TextBox();
            _txtInput.Dock = DockStyle.Fill;
            _txtInput.BorderStyle = BorderStyle.FixedSingle;
            _txtInput.BackColor = Color.White;
            _txtInput.ForeColor = UiTheme.TextColor;
            _txtInput.Font = UiTheme.F(9F, FontStyle.Regular);
            _txtInput.Margin = PreviewTheme.Insets(this, 3, 6, 6, 6);
            FlowLayoutPanel inputButtons = new FlowLayoutPanel();
            inputButtons.AutoSize = true;
            inputButtons.WrapContents = false;
            inputButtons.BackColor = UiTheme.Card;
            inputButtons.Margin = new Padding(0);
            inputButtons.Padding = new Padding(0);
            _btnChooseFile = UiTheme.MakeButton("\u9009\u62E9\u6587\u4EF6\u2026", false, 96, 30);
            _btnChooseFolder = UiTheme.MakeButton("\u9009\u62E9\u6587\u4EF6\u5939\u2026", false, 96, 30);
            _btnChooseFile.Click += BtnChooseFile_Click;
            _btnChooseFolder.Click += BtnChooseFolder_Click;
            inputButtons.Controls.Add(_btnChooseFile);
            inputButtons.Controls.Add(_btnChooseFolder);

            Label l2 = new Label();
            l2.Text = "\u8F93\u51FA\u76EE\u5F55";
            l2.TextAlign = ContentAlignment.MiddleLeft;
            l2.Dock = DockStyle.Fill;
            l2.Margin = new Padding(0);
            l2.ForeColor = UiTheme.TextColor;
            _txtOutput = new TextBox();
            _txtOutput.Dock = DockStyle.Fill;
            _txtOutput.BorderStyle = BorderStyle.FixedSingle;
            _txtOutput.BackColor = Color.White;
            _txtOutput.ForeColor = UiTheme.TextColor;
            _txtOutput.Font = UiTheme.F(9F, FontStyle.Regular);
            _txtOutput.Margin = PreviewTheme.Insets(this, 3, 6, 6, 6);
            FlowLayoutPanel outputButtons = new FlowLayoutPanel();
            outputButtons.AutoSize = true;
            outputButtons.WrapContents = false;
            outputButtons.Anchor = AnchorStyles.Right;
            outputButtons.BackColor = UiTheme.Card;
            outputButtons.Margin = new Padding(0);
            outputButtons.Padding = new Padding(0);
            _btnBrowseOutput = UiTheme.MakeButton("选择目录", false, 96, 30);
            _btnOpenOutput = UiTheme.MakeButton("打开目录", false, 96, 30);
            _btnBrowseOutput.Click += BtnBrowseOutput_Click;
            _btnOpenOutput.Click += BtnOpenOutput_Click;
            outputButtons.Controls.Add(_btnBrowseOutput);
            outputButtons.Controls.Add(_btnOpenOutput);

            Label l3 = new Label();
            l3.Text = "\u89E3\u5305\u9009\u9879";
            l3.TextAlign = ContentAlignment.MiddleLeft;
            l3.Dock = DockStyle.Fill;
            l3.Margin = new Padding(0);
            l3.ForeColor = UiTheme.TextColor;
            FlowLayoutPanel options = new FlowLayoutPanel();
            options.AutoSize = true;
            options.Anchor = AnchorStyles.Left;
            options.WrapContents = false;
            options.BackColor = UiTheme.Card;
            options.Margin = new Padding(0);
            options.Padding = new Padding(0);
            _cboScope = new LightComboBox();
            _cboScope.DropDownStyle = ComboBoxStyle.DropDownList;
            _cboScope.Font = UiTheme.F(9F, FontStyle.Regular);
            _cboScope.Margin = PreviewTheme.Insets(this, 3, 0, 3, 0);
            _cboScope.Items.AddRange(new object[] { "全部皮肤", "仅 Live2D" });
            _cboScope.SelectedIndexChanged += delegate { ApplyScopeState(); };
            _chkFaces = MakeOptionCheck("\u8868\u60C5\u5DEE\u5206");
            _cboGroup = new LightComboBox();
            _cboGroup.DropDownStyle = ComboBoxStyle.DropDownList;
            _cboGroup.Font = UiTheme.F(9F, FontStyle.Regular);
            _cboGroup.Margin = PreviewTheme.Insets(this, 3, 0, 3, 0);
            _cboGroup.Items.AddRange(new object[] { "按模型名", "按容器路径", "按源文件名" });
            _cboScope.Width = PreviewTheme.ComboWidth(_cboScope, 92);
            _cboGroup.Width = PreviewTheme.ComboWidth(_cboGroup, 103);
            _chkSearchByName = MakeOptionCheck("同名关联");
            _chkOverwrite = MakeOptionCheck("覆盖已有");
            _chkBezier = MakeOptionCheck("\u5F3A\u5236\u8D1D\u585E\u5C14");
            _chkAnimationClip = MakeOptionCheck("动画片段");
            options.Controls.Add(_cboScope);
            options.Controls.Add(_chkFaces);
            options.Controls.Add(_cboGroup);
            options.Controls.Add(_chkSearchByName);
            outputButtons.Controls.Add(_chkOverwrite);
            outputButtons.Controls.SetChildIndex(_chkOverwrite, 0);
            options.Controls.Add(_chkBezier);
            options.Controls.Add(_chkAnimationClip);

            FlowLayoutPanel actionButtons = new FlowLayoutPanel();
            actionButtons.Anchor = AnchorStyles.Right;
            actionButtons.FlowDirection = FlowDirection.RightToLeft;
            actionButtons.WrapContents = false;
            actionButtons.BackColor = UiTheme.Card;
            actionButtons.Margin = new Padding(0);
            actionButtons.Padding = new Padding(0);
            _btnStart = UiTheme.MakeButton("开始解包", true, 124, 30);
            _btnCancel = UiTheme.MakeButton("取消解包", false, 84, 30);
            _btnStart.Click += BtnStart_Click;
            _btnCancel.Click += BtnCancel_Click;
            _btnCancel.Enabled = false;
            _btnStart.Margin = PreviewTheme.Insets(this, 6, 0, 0, 0);
            _btnCancel.Margin = Padding.Empty;
            actionButtons.Controls.Add(_btnStart);
            outputButtons.Controls.Add(_btnCancel);
            outputButtons.Controls.SetChildIndex(_btnCancel, 0);

            t.Controls.Add(l2, 0, 0);
            t.Controls.Add(Field(_txtOutput, false), 1, 0);
            t.Controls.Add(outputButtons, 2, 0);
            t.Controls.Add(l1, 0, 1);
            t.Controls.Add(Field(_txtInput, false), 1, 1);
            inputButtons.Anchor = AnchorStyles.Right;
            t.Controls.Add(inputButtons, 2, 1);
            t.Controls.Add(l3, 0, 2);
            // Keep the options independent of the width of the output and cancel buttons.
            var optionRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1,
                Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = UiTheme.Card };
            optionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            optionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            optionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            actionButtons.AutoSize = true;
            optionRow.Controls.Add(options, 0, 0);
            optionRow.Controls.Add(actionButtons, 1, 0);
            t.Controls.Add(optionRow, 1, 2);
            t.SetColumnSpan(optionRow, 2);
            g.Controls.Add(t);
            return g;
        }

        private CheckBox MakeOptionCheck(string text)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            c.BackColor = UiTheme.Card;
            c.ForeColor = UiTheme.TextColor;
            c.Font = UiTheme.F(8.8F, FontStyle.Regular);
            c.Anchor = AnchorStyles.Left;
            c.Margin = PreviewTheme.Insets(this, 5, 0, 3, 0);
            c.UseVisualStyleBackColor = true;
            return c;
        }

        private Control BuildLeftModelsPanel()
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = UiTheme.Card,
                ColumnCount = 1, RowCount = 4, Margin = Padding.Empty, Padding = PreviewTheme.Insets(this, 0, 10, 0, 0) };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 48)));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 40)));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));

            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = PreviewTheme.Insets(this, 14, 0, 14, 0), ColumnCount = 5,
                RowCount = 1, Padding = PreviewTheme.Insets(this, 0, 0, 0, 9) };
            bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var title = new Label { Text = "皮肤库", Font = UiTheme.F(12, FontStyle.Bold), AutoSize = true,
                Anchor = AnchorStyles.Left, ForeColor = UiTheme.TextColor, Margin = Padding.Empty };
            _lblModelCount = new Label { Text = "0", AutoSize = true, Anchor = AnchorStyles.Left,
                Margin = PreviewTheme.Insets(this, 5, 2, 12, 0), ForeColor = UiTheme.Accent, Font = UiTheme.F(9.5f, FontStyle.Bold) };
            _txtSearch = new TextBox { ForeColor = UiTheme.TextColor, Font = UiTheme.F(9.5f, FontStyle.Regular),
                AccessibleName = wiki.Available ? "搜索资源名、舰船、皮肤或标签" : "搜索资源名、舰船或皮肤" };
            _txtSearch.TextChanged += delegate { PopulateModelList(); };
            _typeFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            _typeFilter.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _typeFilter.AccessibleName = "筛选皮肤类型";
            foreach (string kind in GalleryKinds) if (kind != null) _typeFilter.Items.Add(kind);
            _typeFilter.Font = Font;
            _typeFilter.Margin = PreviewTheme.Insets(this, 3, 0, 3, 0);
            bar.ColumnStyles[3].Width = PreviewTheme.ComboWidth(_typeFilter, 106) + _typeFilter.Margin.Horizontal;
            _typeFilter.SelectedIndex = 0;
            _typeFilter.SelectedIndexChanged += delegate { PopulateModelList(); };
            _btnRefresh = UiTheme.MakeButton("刷新", false, 64, 30);
            _btnRefresh.Anchor = AnchorStyles.Right;
            _btnRefresh.Click += BtnRefresh_Click;
            bar.Controls.Add(title, 0, 0);
            bar.Controls.Add(_lblModelCount, 1, 0);
            bar.Controls.Add(SearchBox(), 2, 0);
            bar.Controls.Add(_typeFilter, 3, 0);
            bar.Controls.Add(_btnRefresh, 4, 0);

            _lvModels = new BufferedListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
                HideSelection = false, MultiSelect = false, BorderStyle = BorderStyle.None, BackColor = UiTheme.Card,
                ForeColor = UiTheme.TextColor, Font = UiTheme.F(9.5f, FontStyle.Regular), Margin = Padding.Empty,
                ShowItemToolTips = true, UseCompatibleStateImageBehavior = false, HeaderStyle = ColumnHeaderStyle.Nonclickable };
            _lvModels.Columns.Add("舰船 / 皮肤", PreviewTheme.Px(this, 230));
            _lvModels.Columns.Add("类型", PreviewTheme.Px(this, 90));
            _lvModels.Columns.Add("资源名", PreviewTheme.Px(this, 160));
            _lvModels.Columns.Add("动作组", PreviewTheme.Px(this, 60), HorizontalAlignment.Right);
            _lvModels.Columns.Add("贴图", PreviewTheme.Px(this, 50), HorizontalAlignment.Right);
            _lvModels.Columns.Add("大小", PreviewTheme.Px(this, 86), HorizontalAlignment.Right);
            var rowHeight = new ImageList { ImageSize = new Size(1, Math.Max(24, PreviewTheme.Px(this, 31))) };
            _lvModels.SmallImageList = rowHeight;
            _lvModels.Disposed += delegate { rowHeight.Dispose(); };
            _lvModels.OwnerDraw = true;
            _lvModels.DrawColumnHeader += DrawResourceHeader;
            _lvModels.DrawSubItem += DrawResourceCell;
            _lvModels.SelectedIndexChanged += LvModels_SelectedIndexChanged;
            _lvModels.DoubleClick += LvModels_DoubleClick;
            _lvModels.Resize += LvModels_Resize;
            _lvModels.KeyDown += GalleryKeyDown;
            _lvModels.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || (gallery.Batch == null && (ModifierKeys & Keys.Control) == 0)) return;
                var row = _lvModels.GetItemAt(e.X, e.Y);
                if (row != null) MarkExport((ModelInfo)row.Tag, (ModifierKeys & Keys.Shift) != 0);
            };

            var listHost = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            _emptyList.Dock = DockStyle.Fill;
            _emptyList.ForeColor = UiTheme.Muted;
            _emptyList.TextAlign = ContentAlignment.MiddleCenter;
            _emptyList.Text = "选择输出目录或自动查找皮肤";
            listHost.Controls.Add(_emptyList);
            listHost.Controls.Add(_lvModels);
            var galleryBar=GalleryBar(listHost);
            panel.Controls.Add(bar, 0, 0);
            var area=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=2, Margin=bar.Margin };
            area.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 38)));
            area.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            area.Controls.Add(galleryBar,0,0);
            area.Controls.Add(listHost,0,1);
            panel.Controls.Add(area, 0, 1);
            footer.Dock = DockStyle.Fill;
            footer.Margin = Padding.Empty;
            footer.Padding = PreviewTheme.Insets(this, 14, 5, 14, 5);
            _btnDelete.Dock = allButton.Dock = DockStyle.Right;
            ((ThemedButton)_btnDelete).Danger = true;
            batchTransition = new StateTransition(footer, 160);
            batchTransition.Changed += UpdateFooterColor;
            UpdateFooterColor();
            footer.Paint += delegate(object sender, PaintEventArgs e) {
                float t = batchTransition.Active;
                if (t <= 0) return;
                using (Brush line = new SolidBrush(Color.FromArgb((int)(200 * t), FooterAccent)))
                    e.Graphics.FillRectangle(line, 0, 0, footer.Width, 1);
            };
            _btnDelete.Click += BtnDelete_Click;
            _tip.SetToolTip(_btnDelete, "删除选中皮肤的解包资源（Delete）");
            allButton.Click += delegate {
                ToggleAll();
                if (gallery.Visible) gallery.Focus(); else _lvModels.Focus();
            };
            _tip.SetToolTip(allButton, "仅选择当前筛选结果（Ctrl+A）");
            footer.Controls.Add(galleryHint);
            footer.Controls.Add(allButton);
            footer.Controls.Add(new Panel { Dock = DockStyle.Right, Width = PreviewTheme.Px(this, 8), BackColor = Color.Transparent });
            footer.Controls.Add(_btnDelete);
            panel.Controls.Add(footer, 0, 2);

            Control logPanel = BuildLogPanel();
            logPanel.Margin = PreviewTheme.Insets(this, 14, 0, 14, 12);
            logPanel.Visible = false;
            _logToggle.Click += delegate
            {
                bool expand = !logPanel.Visible;
                panel.RowStyles[3].Height = expand ? PreviewTheme.Px(this, 106) : 0;
                logPanel.Visible = expand;
                _logToggle.Text = expand ? "收起日志  ▾" : "运行日志  ▴";
                if (expand) _txtLog.ScrollToCaret();
            };
            panel.Controls.Add(logPanel, 0, 3);

            return panel;
        }

        private Color FooterAccent
        {
            get { return _config.GalleryDark ? PreviewTheme.AccentLight : PreviewTheme.Accent; }
        }

        private void UpdateFooterColor()
        {
            float t = batchTransition.Active;
            Color baseBg = _config.GalleryDark ? Color.FromArgb(24, 41, 63) : UiTheme.Card;
            footer.BackColor = PreviewTheme.LerpColor(baseBg, FooterAccent, (30f / 255f) * t);
            ((ThemedButton)allButton).Reveal = t;
            // The buttons clear their own corners using the parent's current color.
            footer.Invalidate(true);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && gallery != null && gallery.Batch != null) { SetBatch(false); return true; }
            if (keyData==Keys.F11 || (full && keyData==Keys.Escape)) { ToggleFull(); return true; }
            if (keyData == (Keys.Control | Keys.F))
            {
                LeaveImageRole();
                _txtSearch.Focus();
                _txtSearch.SelectAll();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static void DrawCellText(Graphics graphics, Rectangle cell, string text, Font font, Color ink, bool right)
        {
            if (cell.Width < 12) return;
            cell.Inflate(-6, 0);
            TextRenderer.DrawText(graphics, text, font, cell, ink, TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
                (right ? TextFormatFlags.Right : TextFormatFlags.Left));
        }

        private void DrawResourceHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (var background = new SolidBrush(Color.FromArgb(237, 243, 250)))
                e.Graphics.FillRectangle(background, e.Bounds);
            DrawCellText(e.Graphics, e.Bounds, e.Header.Text, Font, UiTheme.Muted, e.Header.TextAlign == HorizontalAlignment.Right);
        }

        private void DrawResourceCell(object sender, DrawListViewSubItemEventArgs e)
        {
            var box = e.Bounds;
            bool marking = gallery != null && gallery.Batch != null;
            bool selected = marking ? gallery.Batch.Contains((ModelInfo)e.Item.Tag) : e.Item.Selected;
            Color fill = selected ? Color.FromArgb(225, 239, 255) :
                e.ItemIndex % 2 == 0 ? Color.White : Color.FromArgb(247, 250, 253);
            if (_config.GalleryDark) fill=selected ? UiTheme.AccentDark : UiTheme.Header;
            using (var brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, box);
            if (e.ColumnIndex == 0 && selected)
                using (var brush = new SolidBrush(UiTheme.Accent))
                    e.Graphics.FillRectangle(brush, box.Left, box.Top, PreviewTheme.Px(this, 3), box.Height);
            if (marking && e.ColumnIndex == 0)
            {
                int side = PreviewTheme.Px(this, 15);
                ControlPaint.DrawCheckBox(e.Graphics, box.Left + side / 2, box.Top + (box.Height - side) / 2,
                    side, side, selected ? ButtonState.Checked : ButtonState.Normal);
                box.X += side * 2;
                box.Width -= side * 2;
            }
            var item = (ModelInfo)e.Item.Tag;
            if (e.ColumnIndex == 1)
            {
                Color ink;
                switch (item.Kind)
                {
                    case "l2d+": ink = Color.FromArgb(103, 60, 185); break;
                    case "live2d": ink = Color.FromArgb(25, 94, 185); break;
                    case "spine": ink = Color.FromArgb(6, 114, 106); break;
                    default: ink = Color.FromArgb(133, 81, 14); break;
                }
                if (_config.GalleryDark) ink=Color.AliceBlue;
                var tag = Rectangle.Inflate(box, -5, -Math.Max(2, box.Height / 6));
                if (tag.Width <= 0) return;
                using (var brush = new SolidBrush(Color.FromArgb(24, ink))) e.Graphics.FillRectangle(brush, tag);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Font, tag, ink, TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                return;
            }
            DrawCellText(e.Graphics, box, e.SubItem.Text, e.ColumnIndex == 0 ? _lvModels.Font : Font,
                _config.GalleryDark ? Color.AliceBlue : selected ? UiTheme.AccentDown : e.ColumnIndex == 0 ? UiTheme.TextColor : UiTheme.Muted, e.ColumnIndex >= 3);
        }

        private Control BuildDetailsPanel()
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = UiTheme.Card,
                Padding = PreviewTheme.Insets(this, 16, 12, 16, 14), Margin = Padding.Empty, ColumnCount = 1, RowCount = 8 };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 36, 31, 24, 0, 24, 26, 44, 34 })
                panel.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, height)));
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var title = DetailLabel(10, FontStyle.Bold, UiTheme.Muted);
            title.Text = "资源详情";
            _variant.DropDownStyle = ComboBoxStyle.DropDownList;
            _variant.Items.AddRange(new object[] { "Live2D", "动态立绘" });
            _variant.Anchor = AnchorStyles.Right;
            _variant.Margin = Padding.Empty;
            _variant.Font = Font;
            _variant.Width = PreviewTheme.ComboWidth(_variant, 112);
            _variant.Visible = false;
            _variant.SelectionChangeCommitted += delegate { UpdateDetails(); };
            header.Controls.Add(title);
            header.Controls.Add(_variant);
            _lblDetailName = DetailLabel(12.5f, FontStyle.Bold, UiTheme.TextColor);
            _lblDetailMapping = DetailLabel(9, FontStyle.Regular, UiTheme.AccentDark);
            _lblDetailPath = DetailLabel(8.5f, FontStyle.Regular, UiTheme.Muted);
            _lblThumbCaption = DetailLabel(8.5f, FontStyle.Regular, UiTheme.Muted);
            _lblDetailInfo = DetailLabel(9, FontStyle.Regular, UiTheme.TextColor);
            _lblDetailInfo.Padding = PreviewTheme.Insets(this, 10, 0, 0, 0);

            var imageRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill,
                Margin = PreviewTheme.Insets(this, 0, 8, 0, 4), BackColor = Color.FromArgb(242, 247, 252), Padding = new Padding(PreviewTheme.Px(this, 8)) };
            imageRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
            imageRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            imageRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _picTexture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
                Margin = Padding.Empty, Cursor = Cursors.Hand, BackColor = imageRow.BackColor };
            _picTexture.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) _btnPreview.PerformClick();
            };
            _tip.SetToolTip(_picTexture, "双击打开预览");
            imageRow.Controls.Add(_picTexture, 0, 0);
            imageRow.Controls.Add(_lblDetailInfo, 1, 0);

            _btnPreview = UiTheme.MakeButton("打开预览", true, 100, 36);
            _btnPreview.Dock = DockStyle.Fill;
            _btnPreview.Margin = PreviewTheme.Insets(this, 0, 3, 0, 5);
            _btnPreview.Click += BtnPreview_Click;
            var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _btnOpenModelFolder = UiTheme.MakeButton("打开资源文件夹", false, 120, 30);
            _btnCopyJson = UiTheme.MakeButton("复制文件路径", false, 112, 30);
            _btnOpenModelFolder.Dock = _btnCopyJson.Dock = DockStyle.Fill;
            _btnOpenModelFolder.Margin = PreviewTheme.Insets(this, 0, 2, 4, 0);
            _btnCopyJson.Margin = PreviewTheme.Insets(this, 4, 2, 0, 0);
            _btnOpenModelFolder.Click += BtnOpenModelFolder_Click;
            _btnCopyJson.Click += BtnCopyJson_Click;
            buttons.Controls.Add(_btnOpenModelFolder, 0, 0);
            buttons.Controls.Add(_btnCopyJson, 1, 0);
            panel.Controls.Add(header, 0, 0);
            panel.Controls.Add(_lblDetailName, 0, 1);
            panel.Controls.Add(_lblDetailMapping, 0, 2);
            panel.Controls.Add(imageRow, 0, 3);
            panel.Controls.Add(_lblThumbCaption, 0, 4);
            panel.Controls.Add(_lblDetailPath, 0, 5);
            panel.Controls.Add(_btnPreview, 0, 6);
            panel.Controls.Add(buttons, 0, 7);
            return panel;
        }

        private static Label DetailLabel(float size, FontStyle style, Color color)
        {
            return new Label { Dock = DockStyle.Fill, Margin = Padding.Empty, AutoEllipsis = true,
                Font = UiTheme.F(size, style), ForeColor = color, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        }

        private Control BuildLogPanel()
        {
            var g = new Panel { BackColor = UiTheme.LogBg, Padding = PreviewTheme.Insets(this, 12, 8, 8, 6), Dock = DockStyle.Fill };
            _txtLog = new TextBox();
            _txtLog.Dock = DockStyle.Fill;
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.WordWrap = true;
            _txtLog.BorderStyle = BorderStyle.None;
            _txtLog.BackColor = UiTheme.LogBg;
            _txtLog.ForeColor = UiTheme.LogText;
            _txtLog.Font = UiTheme.F(8.5F, FontStyle.Regular);
            _txtLog.TabStop = false;
            _txtLog.Margin = new Padding(0);
            g.Controls.Add(_txtLog);
            return g;
        }

        private Control BuildStatusPanel()
        {
            TableLayoutPanel strip = new TableLayoutPanel();
            strip.Dock = DockStyle.Fill;
            strip.BackColor = UiTheme.Card;
            strip.ColumnCount = 3;
            strip.RowCount = 1;
            strip.Margin = new Padding(0);
            strip.Padding = new Padding(0);
            strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            strip.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            strip.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            strip.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _lblStatus = new Label();
            _lblStatus.Text = "\u5C31\u7EEA";
            _lblStatus.Dock = DockStyle.Fill;
            _lblStatus.AutoSize = false;
            _lblStatus.AutoEllipsis = true;
            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            _lblStatus.ForeColor = UiTheme.Muted;
            _lblStatus.BackColor = UiTheme.Card;
            _lblStatus.Font = UiTheme.F(8.5F, FontStyle.Regular);
            _lblStatus.Margin = PreviewTheme.Insets(this, 14, 0, 0, 0);
            _lblStatus.Padding = new Padding(0);
            _progress = new ProgressBar();
            _progress.Anchor = AnchorStyles.Right;
            _progress.Size = new Size(PreviewTheme.Px(this, 160), PreviewTheme.Px(this, 8));
            _progress.Style = ProgressBarStyle.Blocks;
            _progress.Visible = false;
            _progress.Margin = PreviewTheme.Insets(this, 0, 7, 14, 7);
            strip.Controls.Add(_lblStatus, 0, 0);
            strip.Controls.Add(_progress, 1, 0);
            _logToggle.Anchor = AnchorStyles.Right;
            _logToggle.Margin = PreviewTheme.Insets(this, 8, 0, 14, 0);
            strip.Controls.Add(_logToggle, 2, 0);
            return strip;
        }

        private void LoadConfigToUi()
        {
            _txtInput.Text = _config.LastInput ?? "";
            _txtOutput.Text = !string.IsNullOrEmpty(_config.OutputDir) ? _config.OutputDir : AppPaths.DefaultOutputDir;
            if (_config.GroupOption == "container") _cboGroup.SelectedIndex = 1;
            else if (_config.GroupOption == "fileName") _cboGroup.SelectedIndex = 2;
            else _cboGroup.SelectedIndex = 0;
            _cboScope.SelectedIndex = ExtractScopes.IsAllSkins(_config.ExtractScope) ? 0 : 1;
            _chkFaces.Checked = _config.ExtractFaces;
            _chkSearchByName.Checked = _config.SearchByFilename;
            _chkOverwrite.Checked = _config.Overwrite;
            _chkBezier.Checked = _config.ForceBezier;
            _chkAnimationClip.Checked = _config.AnimationClip;
            ApplyScopeState();
            UpdateDetails();
            UpdateButtonsState();
        }

        private void SaveUiToConfig()
        {
            SaveGallery();
            _config.LastInput = _txtInput.Text.Trim();
            _config.OutputDir = OutputPath;
            _config.ExtractScope = GetScopeOption();
            _config.ExtractFaces = _chkFaces != null && _chkFaces.Checked;
            _config.GroupOption = GetGroupOption();
            _config.SearchByFilename = _chkSearchByName.Checked;
            _config.Overwrite = _chkOverwrite.Checked;
            _config.ForceBezier = _chkBezier.Checked;
            _config.AnimationClip = _chkAnimationClip.Checked;
            if (!full && WindowState == FormWindowState.Normal)
            {
                _config.WindowWidth = ClientSize.Width;
                _config.WindowHeight = ClientSize.Height;
            }
        }

        private string GetGroupOption()
        {
            if (_cboGroup.SelectedIndex == 1) return "container";
            if (_cboGroup.SelectedIndex == 2) return "fileName";
            return "modelName";
        }

        private string GetScopeOption()
        {
            return _cboScope != null && _cboScope.SelectedIndex == 1 ? ExtractScopes.Live2D : ExtractScopes.AllSkins;
        }

        private bool IsAllSkinsScope()
        {
            return ExtractScopes.IsAllSkins(GetScopeOption());
        }

        private void ApplyScopeState()
        {
            bool all = IsAllSkinsScope();
            if (_chkFaces != null) _chkFaces.Enabled = all && !_busy;
            if (_cboGroup != null) _cboGroup.Enabled = !_busy;
            if (_chkSearchByName != null) _chkSearchByName.Enabled = !_busy;
            if (_chkBezier != null) _chkBezier.Enabled = !_busy;
            if (_chkAnimationClip != null) _chkAnimationClip.Enabled = !_busy;
        }

        private void UpdateButtonsState()
        {
            UpdateBatchButtons();
            if (_btnStart != null) _btnStart.Enabled = !_busy && !_scanning && !_deleting;
            if (_btnCancel != null) _btnCancel.Visible = _btnCancel.Enabled = _busy;
            if (_btnChooseFile != null) _btnChooseFile.Enabled = !_busy;
            if (_btnChooseFolder != null) _btnChooseFolder.Enabled = !_busy;
            if (_btnBrowseOutput != null) _btnBrowseOutput.Enabled = !_busy && !_scanning;
            if (_txtOutput != null) _txtOutput.ReadOnly = _busy || _scanning;
            if (_btnSettings != null) _btnSettings.Enabled = !_busy;
            if (_btnFind != null) _btnFind.Enabled = !_busy && !_scanning;
            if (_btnRefresh != null) _btnRefresh.Enabled = !_busy && !_scanning;
            if (_btnOpenModelFolder != null) _btnOpenModelFolder.Enabled = _selectedModel != null;
            if (_btnCopyJson != null) _btnCopyJson.Enabled = _selectedModel != null;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            if (_txtInput != null) _txtInput.ReadOnly = busy;
            if (_cboGroup != null) _cboGroup.Enabled = !busy;
            if (_chkSearchByName != null) _chkSearchByName.Enabled = !busy;
            if (_chkOverwrite != null) _chkOverwrite.Enabled = !busy;
            if (_chkBezier != null) _chkBezier.Enabled = !busy;
            if (_chkAnimationClip != null) _chkAnimationClip.Enabled = !busy;
            if (_cboScope != null) _cboScope.Enabled = !busy;
            ApplyScopeState();
            if (_progress != null)
            {
                _progress.Visible = busy;
                _progress.Style = busy ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
            }
            UpdateButtonsState();
        }

        private void Ui(Action action)
        {
            if (action == null || IsDisposed) return;
            _uiQueue.Enqueue(action);
            ScheduleDrain();
        }

        private void ScheduleDrain()
        {
            if (!IsHandleCreated || System.Threading.Interlocked.Exchange(ref _drainPending, 1) != 0) return;
            try
            {
                BeginInvoke((Action)delegate {
                    DrainUiQueue();
                    System.Threading.Interlocked.Exchange(ref _drainPending, 0);
                    if (!_uiQueue.IsEmpty) ScheduleDrain();
                });
            }
            catch (InvalidOperationException) { System.Threading.Interlocked.Exchange(ref _drainPending, 0); }
        }

        private void DrainUiQueue()
        {
            if (_draining) return;
            _draining = true;
            try
            {
                Action a;
                int n = 0;
                while (n < 300 && _uiQueue.TryDequeue(out a))
                {
                    try { a(); }
                    catch { }
                    n++;
                }
            }
            finally { _draining = false; }
        }

        private void AppendLogLine(string line, bool withTime)
        {
            if (_txtLog == null || _txtLog.IsDisposed) return;
            string text = withTime ? "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line : line;
            if (_txtLog.TextLength > 900000)
            {
                string half = _txtLog.Text.Substring(_txtLog.TextLength / 2);
                _txtLog.Text = half;
                _txtLog.AppendText("[\u65E5\u5FD7\u8FC7\u957F\uFF0C\u5DF2\u6E05\u7A7A\u8F83\u65E9\u5185\u5BB9]" + Environment.NewLine);
            }
            _txtLog.AppendText(text + Environment.NewLine);
            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
        }

        private void OnCliLog(string line)
        {
            Ui(delegate { AppendLogLine(line, false); });
        }

        private void OnCliStatus(string line)
        {
            Ui(delegate
            {
                if (_busy && _lblStatus != null && !_lblStatus.IsDisposed)
                    _lblStatus.Text = AppUtil.Shorten(line, 110);
            });
        }

        internal static void SetCue(TextBox tb, string text)
        {
            try
            {
                if (tb != null && tb.IsHandleCreated)
                    SendMessage(tb.Handle, EM_SETCUEBANNER, (IntPtr)1, text);
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                _split.Panel1MinSize = PreviewTheme.Px(this, 550);
                _split.Panel2MinSize = PreviewTheme.Px(this, 305);
                int desired = (int)(_split.Width * 0.64);
                int max = _split.Width - _split.Panel2MinSize - _split.SplitterWidth;
                if (max < _split.Panel1MinSize) max = _split.Panel1MinSize;
                int dist = Math.Max(_split.Panel1MinSize, Math.Min(desired, max));
                _split.SplitterDistance = dist;
            }
            catch { }
            SetCue(_txtSearch, wiki.Available ? "搜索舰船、皮肤、资源名或标签" : "搜索舰船、皮肤或资源名");
            LoadGallerySource();
            SetCue(_txtInput, "\u9009\u62E9\u6216\u62D6\u5165\u8D44\u6E90\u5305\u3001AssetBundles \u6587\u4EF6\u5939\u3001APK / ZIP");
            SetCue(_txtOutput, "\u89E3\u5305\u8F93\u51FA\u76EE\u5F55");
            string output = OutputPath;
            if (Directory.Exists(output))
            {
                RefreshModelsAsync().ContinueWith(delegate { }, System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
            }
#if DATA_FETCHER
            if (DataFetcher.ShouldPromptOnStartup(_config))
            {
                BeginInvoke((Action)delegate { if (!_closing && !IsDisposed) OpenDataFetcher(true); });
                return;
            }
#endif
            if (!_config.OfflineLiveConfig) SyncLiveConfig();
        }

#if DATA_FETCHER
        private void OpenDataFetcher(bool startupPrompt)
        {
            using (var dlg = new DataFetchDialog(startupPrompt))
            {
                dlg.ApplyTheme(_config.GalleryDark);
                dlg.ShowDialog(this);
                if (startupPrompt && dlg.DontAskAgain)
                {
                    _config.SkipDataPrompt = true;
                    _config.SaveQuiet();
                }
                if (_closing || IsDisposed) return;
                if (dlg.CompletedSuccessfully) ReloadLocalDataTables();
                else if (startupPrompt && !_config.OfflineLiveConfig) SyncLiveConfig();
            }
        }

        private async void ReloadLocalDataTables()
        {
            _nameMap = NameMapping.Load(AppPaths.NamesJsonPath);
            wiki = WikiTags.LoadDefault();
            SetCue(_txtSearch, wiki.Available ? "搜索舰船、皮肤、资源名或标签" : "搜索舰船、皮肤或资源名");
            _txtSearch.AccessibleName = wiki.Available ? "搜索资源名、舰船、皮肤或标签" : "搜索资源名、舰船或皮肤";
            VoiceSource.ReloadTables();
            if (Directory.Exists(OutputPath) && !_busy && !_scanning && !_deleting)
            {
                if (!await RefreshModelsAsync()) return;
            }
            if (!_closing && !IsDisposed) _lblStatus.Text = "本地名称、互动与语音表已刷新";
        }
#endif

        private bool syncingLive;
        private async void SyncLiveConfig()
        {
            if (syncingLive) return;
            syncingLive=true;
            var previous = LiveCatalog.Revision;
            string result = await LiveCatalog.Update(false);
            syncingLive=false;
            if (_closing || IsDisposed || string.IsNullOrEmpty(result)) return;
            AppendLogLine("[Live2D] " + result, true);
            if (previous != LiveCatalog.Revision && !_busy && !_scanning && !_deleting)
                await RefreshModelsAsync();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _closing = true;
            galleryCancel.Cancel();
            if (_busy && _extractor != null)
            {
                try { _extractor.Cancel(); }
                catch { }
            }
            try
            {
                SaveUiToConfig();
                _config.SaveQuiet();
            }
            catch { }
            base.OnFormClosing(e);
        }

        private void EnableFileDrop(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += InputDragEnter;
            c.DragDrop += InputDragDrop;
            foreach (Control child in c.Controls) EnableFileDrop(child);
        }

        private void InputDragEnter(object sender, DragEventArgs e)
        {
            if (!_busy && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            else e.Effect = DragDropEffects.None;
        }

        private void InputDragDrop(object sender, DragEventArgs e)
        {
            if (_busy || _scanning) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            if (files.Length == 1)
            {
                ShowManual(true);
                _txtInput.Text = files[0];
                AppendLogLine("\u5DF2\u8BBE\u7F6E\u8F93\u5165\uFF1A" + files[0], true);
                return;
            }
            string commonDir = null;
            bool sameDir = true;
            foreach (string f in files)
            {
                string d = Path.GetDirectoryName(f);
                if (commonDir == null) commonDir = d;
                else if (!string.Equals(commonDir, d, StringComparison.OrdinalIgnoreCase)) sameDir = false;
            }
            if (sameDir && !string.IsNullOrEmpty(commonDir))
            {
                ShowManual(true);
                _txtInput.Text = commonDir;
                AppendLogLine("\u68C0\u6D4B\u5230\u591A\u4E2A\u6587\u4EF6\uFF0C\u5DF2\u5C06\u8F93\u5165\u5207\u6362\u4E3A\u5176\u6240\u5728\u6587\u4EF6\u5939\uFF08\u5C06\u5904\u7406\u5176\u4E2D\u5168\u90E8\u8D44\u6E90\uFF09\uFF1A" + commonDir, true);
            }
            else
            {
                ShowError("\u8BF7\u53EA\u62D6\u5165\u4E00\u4E2A\u8D44\u6E90\u6587\u4EF6\u3001\u4E00\u4E2A\u6587\u4EF6\u5939\uFF0C\u6216\u540C\u4E00\u6587\u4EF6\u5939\u4E2D\u7684\u591A\u4E2A\u8D44\u6E90\u6587\u4EF6\u3002");
            }
        }

        private void BtnChooseFile_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "\u9009\u62E9\u78A7\u84DD\u822A\u7EBF\u8D44\u6E90\u5305\uFF08\u6CA1\u6709\u540E\u7F00\u540D\u7684\u6587\u4EF6\u4E5F\u53EF\u4EE5\uFF09";
                dlg.Filter = "\u6240\u6709\u6587\u4EF6 (*.*)|*.*|APK / ZIP (*.apk;*.zip)|*.apk;*.zip";
                dlg.CheckFileExists = true;
                dlg.Multiselect = false;
                dlg.InitialDirectory = GetInitialDir(_txtInput.Text.Trim());
                if (dlg.ShowDialog(this) == DialogResult.OK) _txtInput.Text = dlg.FileName;
            }
        }

        private void BtnChooseFolder_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择 AssetBundles，或其中的 painting、spinepainting、live2d 文件夹";
                dlg.ShowNewFolderButton = false;
                string init = GetInitialDir(_txtInput.Text.Trim());
                if (Directory.Exists(init)) dlg.SelectedPath = init;
                if (dlg.ShowDialog(this) == DialogResult.OK) _txtInput.Text = dlg.SelectedPath;
            }
        }

        private string OutputPath { get { return _txtOutput.Text.Trim().Trim('"'); } }

        private async void BtnBrowseOutput_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "\u9009\u62E9\u89E3\u5305\u8F93\u51FA\u76EE\u5F55";
                dlg.ShowNewFolderButton = true;
                string init = GetInitialDir(OutputPath);
                if (Directory.Exists(init)) dlg.SelectedPath = init;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _txtOutput.Text = dlg.SelectedPath;
            }
            await RefreshModelsAsync();
        }

        private void BtnOpenOutput_Click(object sender, EventArgs e)
        {
            string output = OutputPath;
            if (Directory.Exists(output)) ShellOpenFolder(output);
            else ShowError("\u8F93\u51FA\u76EE\u5F55\u8FD8\u4E0D\u5B58\u5728\uFF0C\u89E3\u5305\u540E\u4F1A\u81EA\u52A8\u521B\u5EFA\u3002");
        }

        private void BtnRefresh_Click(object sender, EventArgs e)
        {
            RefreshModelsAsync().ContinueWith(delegate { }, System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
        }

        private void BtnSettings_Click(object sender, EventArgs e)
        {
            using (SettingsForm dlg = new SettingsForm(_config))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _config.CliPath = dlg.CliPath;
                    _config.OfflineLiveConfig = !dlg.UpdateLive;
                    _config.LiveDetailEnhancement = dlg.EnableDetail;
                    _config.ExperimentalAiTextures = dlg.EnableAi;
                    _config.ExperimentalImageSearch = dlg.EnableImageSearch;
                    if (!dlg.EnableImageSearch) LeaveImageRole();
                    _config.ExperimentalRealEsrgan = dlg.EnableRealEsrgan;
                    _config.RealEsrganPath = dlg.RealEsrganPath;
                    _config.Waifu2xPath = dlg.EnginePath;
                    _config.SaveQuiet();
                    if (dlg.UpdateLive) SyncLiveConfig();
                    AppendLogLine("\u8BBE\u7F6E\u5DF2\u4FDD\u5B58\u3002", true);
                }
            }
        }

        private void BtnHelp_Click(object sender, EventArgs e)
        {
            using (HelpForm dlg = new HelpForm())
            {
                dlg.ShowDialog(this);
            }
        }

        private void BtnFind_Click(object sender, EventArgs e) { FindSkins(false); }

        private void FindSkins(bool incomplete)
        {
            if (_busy || _scanning) return;
            using (var finder = new SkinFinderForm(_nameMap, _txtInput.Text.Trim().Trim('"'), _chkFaces.Checked, !IsAllSkinsScope(), wiki))
            {
                finder.SetLibrary(_allModels,tags,_config.GalleryDark);
                if(incomplete) finder.OnlyIncomplete();
                var choice = finder.ShowDialog(this);
                // A device connected after startup can fill missing thumbnails
                // even if the user leaves the finder without extracting.
                var discovered = finder.Request == null ? finder.LoadedSource : finder.Request.Source;
                if (discovered != null) gallery.SetSource(discovered);
                if (choice != DialogResult.OK) return;
                if (finder.Existing != null) { OpenResult(finder.Existing); return; }
                if (finder.Request==null) return;
                _chkFaces.Checked = finder.Request.Faces;
                StartSelected(finder.Request);
            }
        }

        private void OpenResult(ModelInfo model)
        {
            if (gallery.Batch != null) SetBatch(false);
            if (!_lvModels.Items.Cast<ListViewItem>().Any(row=>row.Tag==model))
            {
                ResetGallery();
            }
            SelectCard(model,true);
        }

        private void BtnStart_Click(object sender, EventArgs e)
        {
            StartSelected(null);
        }

        private void StartSelected(SkinRequest request)
        {
            if (_busy || _scanning) return;
            string input = _txtInput.Text.Trim().Trim('"');
            string output = OutputPath;
            if (request == null && string.IsNullOrEmpty(input)) { ShowError("\u8BF7\u5148\u9009\u62E9\u8D44\u6E90\u6587\u4EF6\u6216 AssetBundles \u6587\u4EF6\u5939\u3002"); return; }
            if (request == null && !File.Exists(input) && !Directory.Exists(input)) { ShowError("\u8F93\u5165\u8DEF\u5F84\u4E0D\u5B58\u5728\uFF1A\n" + input); return; }
            if (string.IsNullOrEmpty(output)) { ShowError("\u8BF7\u5148\u9009\u62E9\u8F93\u51FA\u76EE\u5F55\u3002"); return; }
            try { output = Path.GetFullPath(output); }
            catch (Exception ex) { ShowError("\u8F93\u51FA\u76EE\u5F55\u65E0\u6548\uFF1A" + ex.Message); return; }
            if (request == null && Directory.Exists(input))
            {
                if (AppUtil.IsSameOrInside(output, input))
                {
                    ShowError("\u8F93\u51FA\u76EE\u5F55\u4E0D\u80FD\u4E0E\u8F93\u5165\u76EE\u5F55\u76F8\u540C\uFF0C\u4E5F\u4E0D\u80FD\u4F4D\u4E8E\u8F93\u5165\u76EE\u5F55\u5185\u90E8\u3002\n\u8BF7\u9009\u62E9\u5176\u4ED6\u8F93\u51FA\u76EE\u5F55\u3002");
                    return;
                }
            }
            if (request == null && File.Exists(input))
            {
                string ext = Path.GetExtension(input).ToLowerInvariant();
                if (ext == ".7z" || ext == ".rar") { ShowError("\u6682\u4E0D\u652F\u6301 .7z / .rar\u3002\u8BF7\u5148\u624B\u52A8\u89E3\u538B\uFF0C\u7136\u540E\u9009\u62E9\u89E3\u538B\u51FA\u7684\u6587\u4EF6\u5939\u3002"); return; }
            }
            string cli = AppPaths.ResolveCli(_config.CliPath);
            try { Directory.CreateDirectory(output); }
            catch (Exception ex) { ShowError("\u65E0\u6CD5\u521B\u5EFA\u8F93\u51FA\u76EE\u5F55\uFF1A\n" + ex.Message); return; }

            SaveUiToConfig();
            _config.SaveQuiet();
            SetBusy(true);
            AppendLogLine("", false);
            AppendLogLine("============================================================", false);
            AppendLogLine("输入：" + (request == null ? input : request.Source.ToString()), true);
            AppendLogLine("\u8F93\u51FA\uFF1A" + output, true);
            AppendLogLine("解包范围：" + (request == null ? _cboScope.Text : "勾选的皮肤") +
                ((request != null || IsAllSkinsScope()) && _chkFaces.Checked ? "，含表情差分" : ""), true);
            _lblStatus.Text = "\u6B63\u5728\u51C6\u5907\u89E3\u5305\u2026";

            ExtractOptions opt = new ExtractOptions();
            opt.Input = input;
            opt.Output = output;
            opt.CliPath = cli;
            opt.Selection = request;
            opt.Scope = request == null ? GetScopeOption() : ExtractScopes.AllSkins;
            opt.ExtractFaces = request == null ? IsAllSkinsScope() && _chkFaces.Checked : request.Faces;
            opt.GroupOption = GetGroupOption();
            opt.SearchByFilename = _chkSearchByName.Checked;
            opt.Overwrite = _chkOverwrite.Checked;
            opt.ForceBezier = _chkBezier.Checked;
            opt.AnimationClip = _chkAnimationClip.Checked;
            Extractor extractor = new Extractor();
            _extractor = extractor;
            StartExtractionAsync(extractor, opt);
        }

        private async void StartExtractionAsync(Extractor extractor, ExtractOptions opt)
        {
            ExtractionResult res;
            try
            {
                res = await Task.Run(delegate
                {
                    return extractor.Run(opt,
                        delegate(string line) { OnCliLog(line); },
                        delegate(string line) { OnCliStatus(line); });
                });
            }
            catch (Exception ex)
            {
                res = new ExtractionResult();
                res.Error = "\u89E3\u5305\u8FC7\u7A0B\u51FA\u73B0\u672A\u9884\u671F\u7684\u9519\u8BEF\uFF1A" + ex.Message;
            }
            DrainUiQueue();
            if (_closing || IsDisposed) return;
            SetBusy(false);
            await OnExtractionFinishedAsync(res);
            if (!_closing && !IsDisposed && res.Success && !res.Cancelled && opt.Selection!=null && opt.Selection.OpenAfter!=null)
            {
                var match=SkinFinderForm.FindExport(_allModels,opt.Selection.OpenAfter);
                if (match!=null && !match.Incomplete) OpenResult(match);
                else _lblStatus.Text="未找到完整的预览资源，请检查运行日志";
            }
        }

        private async Task OnExtractionFinishedAsync(ExtractionResult res)
        {
            if (res.Cancelled)
            {
                AppendLogLine("[已取消] 已完成的文件可在输出目录中查看。", true);
                await RefreshModelsAsync();
                if (!_closing) _lblStatus.Text = "已取消";
                return;
            }
            foreach (string warning in res.Warnings)
                AppendLogLine("[警告] " + warning, true);

            if (!res.Success)
            {
                string error = res.Error ?? ("导出程序退出码 " + res.ExitCode + "，请查看运行日志。");
                AppendLogLine("[错误] " + error, true);
                _lblStatus.Text = "解包失败";
                ShowError(error);
                return;
            }
            bool scanned = await RefreshModelsAsync();
            if (_closing || IsDisposed || !scanned) return;
            if (!_config.OfflineLiveConfig && _allModels.Exists(m=>m.Kind=="live2d" || m.Kind=="l2d+")) SyncLiveConfig();
            string message = res.Warnings.Count > 0 ? "部分完成，详见日志" : "解包完成";
            if (_allModels.Count == 0)
                message = "输出目录中没有可预览的皮肤，请检查所选目录和运行日志";
            else
                message += "  ·  " + SkinScanner.Describe(_allModels);
            _lblStatus.Text = message;
            AppendLogLine("[结果] " + message, true);
        }

        private async void BtnCancel_Click(object sender, EventArgs e)
        {
            if (!_busy) return;
            _btnCancel.Enabled = false;
            _lblStatus.Text = "\u6B63\u5728\u53D6\u6D88\u89E3\u5305\u2026";
            if (_extractor != null)
            {
                try { _extractor.Cancel(); }
                catch { }
            }
            await Task.Yield();
        }

        private async Task<bool> RefreshModelsAsync()
        {
            if (_scanning) return false;
            string dir = OutputPath;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                _libraryRoot = null;
                restorePath=restoreTop=null;
                _allModels.Clear();
                gallery.SetLibrary(_allModels);
                PopulateModelList();
                _lblStatus.Text = "就绪";
                return false;
            }
            _scanning = true;
            UpdateButtonsState();

            _lblStatus.Text = "正在扫描皮肤资源…";
            try
            {
                NameMapping names = _nameMap;
                List<ModelInfo> found = await Task.Run(delegate { return SkinScanner.Scan(dir, names); });
                // A download may have completed while the initial scan was using the old names.
                if (names != _nameMap && !_closing && !IsDisposed)
                {
                    names = _nameMap;
                    found = await Task.Run(delegate { return SkinScanner.Scan(dir, names); });
                }
                if (_closing || IsDisposed || !string.Equals(dir, OutputPath, StringComparison.OrdinalIgnoreCase)) return false;
                _allModels.Clear();
                _libraryRoot = Path.GetFullPath(dir);
                _allModels.AddRange(found);
                gallery.SetLibrary(found);
                PopulateModelList();
                _lblStatus.Text = SkinScanner.Describe(_allModels);
                return true;
            }
            catch (Exception ex)
            {
                AppendLogLine("[错误] 扫描输出目录失败：" + ex.Message, true);
                _lblStatus.Text = "扫描输出目录失败";
                return false;
            }
            finally
            {
                _scanning = false;
                if (!IsDisposed) UpdateButtonsState();
            }
        }

        private void PopulateModelList()
        {
            if (resettingGallery || _lvModels == null || _lvModels.IsDisposed) return;
            if (resetButton != null) resetButton.Enabled = imageRole != null || _txtSearch.Text.Length > 0 || _typeFilter.SelectedIndex > 0 ||
                order.SelectedIndex > 0 || filters.Any(value => value.Length > 0);
            // Keep native single-selection semantics while the list is behind the gallery.
            if (!_lvModels.IsHandleCreated) { var handle = _lvModels.Handle; }
            var matches = wiki.GallerySearch(_txtSearch.Text);
            if (restoreTop==null && gallery!=null) restoreTop=gallery.TopPath;
            string previous = restorePath ?? (ActiveModel != null ? ActiveModel.JsonPath : null);
            _updatingList = true;
            try
            {
                _lvModels.BeginUpdate();
                _lvModels.Items.Clear();
                ModelInfo toSelect = null;
                foreach (ModelInfo m in Ordered())
                {
                    if (imageRole == null && !matches(m)) continue;
                    if (imageRole == null && _typeFilter.SelectedIndex > 0 && (_typeFilter.Text == SkinPairs.Label ? !m.IsDual : m.KindLabel != _typeFilter.Text)) continue;
                    var item = new ListViewItem(string.IsNullOrEmpty(m.DisplayName) ? m.AssetName : m.DisplayName);
                    item.Tag = m;
                    item.SubItems.Add(m.DetailKind);
                    item.SubItems.Add(m.AssetName);
                    item.SubItems.Add(m.MotionGroupCount > 0 ? m.MotionGroupCount.ToString() : "\u2014");
                    item.SubItems.Add(m.TextureCount.ToString());
                    item.SubItems.Add(ModelScanner.FormatSize(m.TotalBytes));
                    item.ToolTipText = m.KindLabel + "\n" + (!string.IsNullOrEmpty(m.DisplayName) ? m.DisplayName + "\n" : "") + m.JsonPath;
                    _lvModels.Items.Add(item);
                    if (m.Spine != null) item.ToolTipText += "\n" + m.Spine.JsonPath;
                    if (m.Forms != null) item.ToolTipText += "\n另一形态 · " + m.Forms[1].JsonPath;
                    if (m.ContainsPath(previous))
                        toSelect = m;
                }
                int total = _allModels.Count;
                int shown = _lvModels.Items.Count;
                _lblModelCount.Text = shown == total ? total.ToString() : shown + "/" + total;
                _emptyList.Text = total == 0 ? "选择输出目录或自动查找皮肤" : "没有匹配项，请调整搜索词或类型";
                SyncViewVisibility();
                BindGallery();
                if (gallery.Batch != null && gallery.Batch.Count == 1) toSelect = gallery.Batch.First();
                if (toSelect != null)
                {
                    foreach (ListViewItem it in _lvModels.Items)
                    {
                        ModelInfo mi = it.Tag as ModelInfo;
                        if (mi != null && ReferenceEquals(mi, toSelect))
                        {
                            it.Selected = true;
                            it.Focused = true;
                            _lvModels.EnsureVisible(it.Index);
                            _selectedModel = mi;
                            break;
                        }
                    }
                }
                else if (_lvModels.Items.Count > 0)
                {
                    _lvModels.Items[0].Selected = true;
                    _lvModels.Items[0].Focused = true;
                    _selectedModel = _lvModels.Items[0].Tag as ModelInfo;
                }
                else
                {
                    _selectedModel = null;
                }
            }
            finally
            {
                _lvModels.EndUpdate();
                _updatingList = false;
            }
            SelectVariant(previous);
            gallery.Locate(_selectedModel, restoreTop);
            if (_libraryRoot != null) restorePath = restoreTop = null;
            else if (_lvModels.Items.Count == 0 && restorePath == null) restoreTop = null;
            LvModels_Resize(null, EventArgs.Empty);
            UpdateDetails();
            UpdateButtonsState();
        }

        private void LvModels_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_updatingList) return;
            // Native list focus can move independently of the sole checked skin.
            if (gallery.Batch != null && gallery.Batch.Count == 1 &&
                (_lvModels.SelectedItems.Count == 0 || !gallery.Batch.Contains((ModelInfo)_lvModels.SelectedItems[0].Tag))) return;
            if (_lvModels.SelectedItems.Count == 0)
            {
                _selectedModel = null;
                UpdateDetails();
                return;
            }
            ListViewItem item = _lvModels.SelectedItems[0];
            var previous = ActiveModel;
            _selectedModel = item.Tag as ModelInfo;
            if (gallery!=null) gallery.Locate(_selectedModel,null);
            SelectVariant(previous==null ? null : previous.JsonPath);
            UpdateDetails();
            UpdateButtonsState();
        }

        private void LvModels_DoubleClick(object sender, EventArgs e)
        {
            if (gallery.Batch != null) return;
            ModelInfo m = ActiveModel;
            if (m != null && File.Exists(m.JsonPath)) ShellSelectFile(m.JsonPath);
        }

        private void LvModels_Resize(object sender, EventArgs e)
        {
            if (_lvModels.Columns.Count < 6 || _lvModels.ClientSize.Width < 100) return;
            // Reserve space even while the native list is still adding its vertical scrollbar.
            int width = _lvModels.Width - SystemInformation.VerticalScrollBarWidth - 3;
            float scale = PreviewTheme.Dpi(this) / 96f;
            bool wide = width >= 665 * scale;
            int[] widths = { 0, (int)(79 * scale), 0, wide ? (int)(61 * scale) : 0,
                wide ? (int)(46 * scale) : 0, (int)(86 * scale) };
            int remaining = Math.Max(0, width - widths[1] - widths[3] - widths[4] - widths[5]);
            widths[2] = (int)(remaining * .41f);
            widths[0] = remaining - widths[2];
            var cols = _lvModels.Columns;
            for (int i = 0; i < widths.Length; i++)
                if (cols[i].Width > widths[i]) cols[i].Width = widths[i];
            for (int i = 0; i < widths.Length; i++)
                if (cols[i].Width < widths[i]) cols[i].Width = widths[i];
        }

        private void SelectVariant(string previous)
        {
            if (_selectedModel==null || (_selectedModel.Spine==null && _selectedModel.Forms==null)) return;
            var forms=_selectedModel.Forms;
            _variant.Items.Clear();
            _variant.Items.AddRange(forms==null ? new object[] { "Live2D", "动态立绘" } : new object[] { "形态一", "形态二" });
            _variant.SelectedIndex=(forms==null ? _selectedModel.Spine : forms[1]).ContainsPath(previous) ? 1 : 0;
        }

        private ModelInfo ActiveModel
        {
            get
            {
                if (_selectedModel!=null && _selectedModel.Forms!=null)
                    return _selectedModel.Forms[_variant.SelectedIndex==1 ? 1 : 0];
                if (_selectedModel == null || _selectedModel.Spine == null) return _selectedModel;
                return _variant.SelectedIndex == 1 ? _selectedModel.Spine : _selectedModel.Live2D;
            }
        }

        private void UpdatePreviewAction(int checkedCount)
        {
            if (_btnPreview == null) return;
            ModelInfo m = ActiveModel;
            string label, tip;
            if (checkedCount > 1)
            {
                label = "同时预览 " + checkedCount + " 个";
                tip = "同时在独立窗口打开已勾选的 " + checkedCount + " 个皮肤预览。";
            }
            else if (m == null)
            {
                label = "打开预览";
                tip = "";
            }
            else if (_selectedModel.IsDual)
            {
                label = "预览双形态  ·  " + m.KindLabel;
                tip = "在预览窗口顶部可切换另一形态。";
            }
            else if (m.Kind == "live2d")
            {
                label = "预览 Live2D";
                tip = "按住 Shift 打开沉浸预览。左键互动，左键拖动平移，滚轮缩放。";
            }
            else if (m.Kind == "spine")
            {
                label = "预览动态立绘";
                tip = "在独立窗口播放 Spine 动画，可切换动作、暂停、拖动和缩放。";
            }
            else
            {
                label = m.Kind == "face" ? "预览表情差分" : "预览静态立绘";
                tip = "内置预览原图，滚轮缩放，双击复位。按住 Shift 点击可尝试用系统默认程序打开。";
            }
            _btnPreview.Text = label;
            _btnPreview.Enabled = !_busy && (checkedCount > 1 || m != null);
            _tip.SetToolTip(_btnPreview, tip);
        }

        private void UpdateDetails()
        {
            ModelInfo m = ActiveModel;
            bool plus = _selectedModel != null && _selectedModel.IsDual;
            _variant.Visible = plus;
            if (m == null)
            {
                _lblDetailName.Text = "\u672A\u9009\u62E9\u8D44\u6E90";
                _lblDetailMapping.Text = "\u4ECE\u5DE6\u4FA7\u5217\u8868\u9009\u62E9\u4E00\u4E2A\u76AE\u80A4\u8D44\u6E90";
                _lblDetailPath.Text = "";
                _lblDetailInfo.Text = "";
                _lblThumbCaption.Text = "\u8D44\u6E90\u9884\u89C8";
                _btnCopyJson.Text = "复制文件路径";
                SetPicture(null);
                _tip.SetToolTip(_lblDetailName, "");
                _tip.SetToolTip(_lblDetailMapping, "");
                _tip.SetToolTip(_lblDetailPath, "");
                _tip.SetToolTip(_lblDetailInfo, "");
                UpdateButtonsState();
                return;
            }
            string display = _selectedModel.DisplayName;
            _lblDetailName.Text = string.IsNullOrEmpty(display) ? m.AssetName : display;
            _lblDetailMapping.Text = plus ? SkinPairs.Label + "    " + (_selectedModel.Forms==null ? _selectedModel.AssetName : m.AssetName) :
                string.IsNullOrEmpty(display) ? m.KindLabel : m.KindLabel + "    " + m.AssetName +
                (m.DisplayApproximate ? "（按舰船名匹配）" : "");
            if(m.MissingForm!=null) _lblDetailMapping.Text="缺另一形态 · "+m.MissingForm;
            _lblDetailPath.Text = m.JsonPath;
            string moc = string.IsNullOrEmpty(m.MocFileName) ? "\u2014" : m.MocFileName;
            string size = ModelScanner.FormatSize(m.TotalBytes);
            string dimensions = (m.ImageWidth > 0 && m.ImageHeight > 0)
                ? m.ImageWidth + " \u00D7 " + m.ImageHeight + " \u50CF\u7D20"
                : "\u2014";

            bool isLive2D = m.Kind == "live2d";
            if (isLive2D)
            {
                _lblDetailInfo.Text = "动作组  " + m.MotionGroupCount + "\n" +
                                      "动作  " + m.MotionCount + "\n" +
                                      "贴图  " + m.TextureCount + " 张\n" +
                                      "大小  " + size;
                _btnCopyJson.Text = "\u590D\u5236 JSON \u8DEF\u5F84";
                _lblThumbCaption.Text = "Live2D 图集贴图";
            }
            else if (m.Kind == "spine")
            {
                _lblDetailInfo.Text = "动态立绘 · Spine\n" +
                                      "贴图  " + m.TextureCount + " 张\n" +
                                      dimensions + "\n" + size;
                _btnCopyJson.Text = "\u590D\u5236\u9AA8\u67B6\u8DEF\u5F84";
                _lblThumbCaption.Text = "Spine 图集贴图";
            }
            else
            {
                _lblDetailInfo.Text = m.DetailKind + "\n" + dimensions + "\n" + size;
                _btnCopyJson.Text = "\u590D\u5236\u56FE\u7247\u8DEF\u5F84";
                _lblThumbCaption.Text = m.Kind == "face"
                    ? "\u8868\u60C5\u5DEE\u5206\u9884\u89C8"
                    : "\u9759\u6001\u7ACB\u7ED8\u9884\u89C8";
            }
            LoadThumbnail(m);
            _tip.SetToolTip(_lblDetailName, (m.DisplayName ?? "") + "\n" + m.JsonPath);
            _tip.SetToolTip(_lblDetailMapping, m.MissingForm==null ? m.DisplayName : "工具 → 检查资源并查找补全来源，补全 "+m.MissingForm);
            _tip.SetToolTip(_lblDetailPath, m.JsonPath);
            _tip.SetToolTip(_lblDetailInfo, _lblDetailInfo.Text + "\n" +
                (moc == "—" ? "" : moc + "\n") + m.FolderPath);
            UpdateButtonsState();
        }

        private void SetPicture(Image img)
        {
            if (_picTexture == null) return;
            Image old = _picTexture.Image;
            _picTexture.Image = img;
            if (old != null && !ReferenceEquals(old, img))
            {
                try { old.Dispose(); } catch { }
            }
        }

        private void LoadThumbnail(ModelInfo m)
        {
            if (m == null || string.IsNullOrEmpty(m.TextureFirstPath) || !File.Exists(m.TextureFirstPath))
            {
                SetPicture(null);
                _lblThumbCaption.Text = "暂无可用预览图";
                return;
            }
            try
            {
                using (FileStream fs = new FileStream(m.TextureFirstPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image src = Image.FromStream(fs))
                {
                    int max = 480;
                    double scale = Math.Min((double)max / src.Width, (double)max / src.Height);
                    if (scale > 1.0) scale = 1.0;
                    int tw = Math.Max(1, (int)(src.Width * scale));
                    int th = Math.Max(1, (int)(src.Height * scale));
                    Bitmap thumb = new Bitmap(tw, th);
                    using (Graphics gr = Graphics.FromImage(thumb))
                    {
                        gr.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        gr.DrawImage(src, 0, 0, tw, th);
                    }
                    SetPicture(thumb);
                }
            }
            catch
            {
                SetPicture(null);
                _lblThumbCaption.Text = "图片无法预览，请检查文件完整性";
            }
        }

        private void PreviewPainting(ModelInfo selected, Action<string> external)
        {
            string path = selected.TextureFirstPath;
            if (external != null)
            {
                try { external(path); return; }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    AppendLogLine("[图片预览] 系统看图程序未能打开图片，改用内置预览。" + ex.Message, true);
                }
            }
            var viewer = new PaintingPreview(selected, Screen.FromControl(this).WorkingArea);
            try { viewer.Show(this); }
            catch { viewer.Dispose(); throw; }
        }

        private static void OpenExternalPng(string path)
        {
            using (Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { }
        }

        private void BtnPreview_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            if (gallery.Batch != null && gallery.Batch.Count > 1) { MultiPreview(); return; }
            var selected = ActiveModel;
            if (selected == null) return;
            try
            {
                if (selected.Kind != "live2d" && selected.Kind != "spine")
                {
                    try
                    {
                        PreviewPainting(selected, (ModifierKeys & Keys.Shift) != 0 ? (Action<string>)OpenExternalPng : null);
                    }
                    catch (Exception ex)
                    {
                        ShowError("无法读取立绘图片，请检查文件是否存在、可读且完整。\n" +
                            selected.TextureFirstPath + "\n" + ex.Message);
                        return;
                    }
                    Remember();
                    return;
                }
                LaunchDynamic(_selectedModel, selected, (ModifierKeys & Keys.Shift) != 0);
                Remember();
                _lblStatus.Text = "正在打开预览窗口  " + selected.AssetName;
                AppendLogLine("[窗口预览] " + selected.AssetName, true);
            }
            catch (Exception ex) { ShowError("无法打开预览窗口。\n" + ex.Message); }
        }

        private static void LaunchDynamic(ModelInfo card, ModelInfo selected, bool immersive)
        {
            if (!File.Exists(selected.JsonPath)) throw new FileNotFoundException("找不到模型文件，请刷新列表。");
            string arguments = "--preview " + Extractor.QuoteArg(selected.JsonPath);
            if (card.Spine != null)
            {
                var alternate = selected == card.Live2D ? card.Spine : card.Live2D;
                arguments += " --alternate " + Extractor.QuoteArg(alternate.JsonPath);
            }
            if (immersive) arguments += " --immersive";
            var launch = new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                WorkingDirectory = AppPaths.BaseDir,
                UseShellExecute = false,
                Arguments = arguments
            };
            using (Process child = Process.Start(launch)) { }
        }

        private static bool DynamicCard(ModelInfo model)
        {
            return model.IsDual || model.Kind == "live2d" || model.Kind == "spine";
        }

        private void MultiPreview()
        {
            var models = _lvModels.Items.Cast<ListViewItem>().Select(row => (ModelInfo)row.Tag)
                .Where(gallery.Batch.Contains).ToList();
            int dynamicCount = models.Count(DynamicCard);
            if (dynamicCount > 6 && MessageBox.Show(this, "将同时打开 " + dynamicCount +
                " 个动态预览窗口，可能占用较多显存。要继续吗？", "同时预览", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            var failures = new List<string>();
            int offset = 0;
            foreach (var model in models)
            {
                try
                {
                    if (DynamicCard(model))
                        LaunchDynamic(model, model.Live2D ?? (model.Forms == null ? model : model.Forms[0]), false);
                    else
                    {
                        var viewer = new PaintingPreview(model, area);
                        try
                        {
                            viewer.Location = new Point(Math.Max(area.Left, Math.Min(area.Right - viewer.Width, viewer.Left + offset)),
                                Math.Max(area.Top, Math.Min(area.Bottom - viewer.Height, viewer.Top + offset)));
                            viewer.Show(this);
                            offset += 28;
                        }
                        catch { viewer.Dispose(); throw; }
                    }
                }
                catch (Exception ex) { failures.Add(model.AssetName + " · " + ex.Message); }
            }
            _lblStatus.Text = "已打开 " + (models.Count - failures.Count) + " 个预览窗口";
            if (failures.Count != 0) ShowError("以下预览无法打开：\n" + string.Join("\n", failures));
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ShellOperation
        {
            public IntPtr Owner;
            public uint Operation;
            public string From, To;
            public ushort Flags;
            [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
            public IntPtr Mappings, Title;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation(ref ShellOperation operation);

        private static void RecycleExports(IntPtr owner, string[] targets)
        {
            const ushort silent = 0x4, allowUndo = 0x40, warnIfPermanent = 0x4000, noConfirmation = 0x10, noErrorUI = 0x400;
            var operation = new ShellOperation
            {
                Owner = owner, Operation = 3, From = string.Join("\0", targets) + "\0\0",
                Flags = silent | allowUndo | warnIfPermanent | noConfirmation | noErrorUI
            };
            int result = SHFileOperation(ref operation);
            int remaining = targets.Count(path => File.Exists(path) || Directory.Exists(path));
            if (result != 0 || operation.Aborted || remaining != 0)
                throw new IOException("操作未完全成功，原位置剩余 " + remaining + " / " + targets.Length +
                    " 个路径。请检查回收站，关闭相关预览后重试。" + (result == 0 ? "" : "  系统错误码 " + result));
        }

        // Windows Shell needs an STA. Keep the confirmation window responsive for large libraries.
        private static Task RecycleAsync(IntPtr owner, string[] targets)
        {
            var done = new TaskCompletionSource<bool>();
            var thread = new System.Threading.Thread(new System.Threading.ThreadStart(delegate
            {
                try { RecycleExports(owner, targets); done.SetResult(true); }
                catch (Exception ex) { done.SetException(ex); }
            }));
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            return done.Task;
        }

        private sealed class RemovalDialog : Form
        {
            readonly Label heading = new Label { Dock = DockStyle.Fill, Font = UiTheme.F(13, FontStyle.Bold) };
            readonly Label note = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
            readonly ListView list = new BufferedListView { Dock = DockStyle.Fill, View = View.Details,
                FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, ShowItemToolTips = true,
                BorderStyle = BorderStyle.None, HideSelection = false };
            readonly Button confirm = UiTheme.MakeButton("移入回收站", true, 124, 34);
            readonly Button cancel = UiTheme.MakeButton("取消", false, 88, 34);
            internal ExportRemoval.Plan Plan;
            internal bool Attempted;
            internal string Error;
            readonly string prefix;
            bool working;

            internal RemovalDialog(MainForm owner, string root, ModelInfo[] models, bool oneForm)
            {
                Text = "删除已解包资源";
                prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                Font = UiTheme.F(9.5f, FontStyle.Regular);
                StartPosition = FormStartPosition.CenterParent;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MinimizeBox = MaximizeBox = ShowInTaskbar = ShowIcon = false;
                int height = models.Length > 5 ? 420 : 330;
                UiTheme.FitWindow(this, 698, height, 698, 330, false);
                bool dark = owner._config.GalleryDark;
                BackColor = dark ? UiTheme.Header : UiTheme.Bg;
                ForeColor = list.ForeColor = dark ? Color.AliceBlue : UiTheme.TextColor;
                list.BackColor = dark ? Color.FromArgb(28, 49, 72) : UiTheme.Card;
                note.ForeColor = dark ? Color.LightSteelBlue : UiTheme.Muted;
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = PreviewTheme.Insets(this, 20, 18, 20, 14),
                    ColumnCount = 1, RowCount = 4 };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 38)));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 68)));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 54)));
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
                    Padding = PreviewTheme.Insets(this, 0, 12, 0, 0), WrapContents = false };
                confirm.Enabled = false;
                confirm.BackColor = Color.FromArgb(191, 53, 68);
                confirm.FlatAppearance.MouseOverBackColor = Color.FromArgb(163, 36, 54);
                confirm.FlatAppearance.MouseDownBackColor = Color.FromArgb(139, 31, 47);
                cancel.DialogResult = DialogResult.Cancel;
                CancelButton = cancel;
                buttons.Controls.AddRange(new Control[] { confirm, cancel });
                layout.Controls.Add(heading, 0, 0);
                layout.Controls.Add(note, 0, 1);
                layout.Controls.Add(list, 0, 2);
                layout.Controls.Add(buttons, 0, 3);
                Controls.Add(layout);
                heading.Text = "正在检查 " + models.Length + " 项资源…";
                Shown += async delegate
                {
                    cancel.Focus();
                    try
                    {
                        var plan = await Task.Run(() => new ExportRemoval.Plan(root, models));
                        if (IsDisposed || !Visible) return;
                        Plan = plan;
                        ShowPlan(oneForm);
                    }
                    catch (Exception ex) { if (!IsDisposed) Failure(ex); }
                };
                FormClosing += delegate(object sender, FormClosingEventArgs e) { if (working) e.Cancel = true; };
                confirm.Click += async delegate
                {
                    if (working || Plan == null || Plan.Items.Length == 0) return;
                    working = true;
                    confirm.Enabled = cancel.Enabled = false;
                    heading.Text = "正在复核路径…";
                    try
                    {
                        await Task.Run(() => Plan.Recheck(root));
                        if (!owner.CurrentLibrary(root)) throw new IOException("目录已更改，请刷新后重试。");
                        heading.Text = "正在移入回收站…";
                        Attempted = true;
                        await RecycleAsync(Handle, Plan.Items);
                        working = false;
                        DialogResult = DialogResult.OK;
                    }
                    catch (Exception ex)
                    {
                        working = false;
                        cancel.Enabled = true;
                        Failure(ex);
                    }
                };
            }

            void Failure(Exception ex)
            {
                confirm.Enabled = false;
                Error = ex.Message;
                heading.Text = Attempted ? "请核对处理结果" : "未删除任何资源";
                note.Text = ex.Message;
                cancel.Text = "关闭";
            }

            void ShowPlan(bool oneForm)
            {
                int count = Plan.Ready.Count, skipped = Plan.Skipped.Count;
                int dual = Plan.Ready.Keys.Count(m => m.IsDual);
                heading.Text = count == 0 ? "没有可安全删除的资源" : "将 " + count + " 项已解包资源移入回收站？";
                if (skipped > 0) heading.Text += "    跳过 " + skipped + " 项";
                string scope = oneForm ? "仅删除当前形态，保留另一形态。" :
                    dual > 0 ? "其中 " + dual + " 张双形态卡片将同时删除两种形态。" : "";
                note.Text = count == 0 ? "请查看下方原因，检查对应路径后刷新皮肤库。" :
                    scope + (Plan.Ready.Keys.All(m => m.Kind == "static" || m.Kind == "face")
                    ? "仅处理选中的 PNG 图片。" : "模型目录内的贴图、动作、语音缓存和互动设置将一并移除。") +
                    "\n不会改动游戏原包。若 Windows 提示永久删除，可选择取消。\n输出目录  " + prefix;
                list.BeginUpdate();
                list.Columns.Add("皮肤", PreviewTheme.Px(this, 176));
                list.Columns.Add("范围", PreviewTheme.Px(this, 112));
                list.Columns.Add("资源路径 / 跳过原因", PreviewTheme.Px(this, 330));
                foreach (var item in Plan.Skipped) AddRow(item.Key, "跳过", item.Value.Replace("\n", "  "), true);
                foreach (var item in Plan.Ready)
                    foreach (var path in item.Value)
                        AddRow(item.Key, oneForm ? "仅当前形态" : item.Key.IsDual ? "双形态 · 两份" : item.Key.KindLabel, path, false);
                list.EndUpdate();
                list.AutoResizeColumns(ColumnHeaderAutoResizeStyle.ColumnContent);
                for (int i = 0; i < 3; i++)
                    list.Columns[i].Width = Math.Max(list.Columns[i].Width + PreviewTheme.Px(this, 12), PreviewTheme.Px(this, new[] { 176, 112, 330 }[i]));
                confirm.Enabled = count > 0;
                if (count == 0) cancel.Text = "关闭";
            }

            void AddRow(ModelInfo model, string scope, string path, bool skipped)
            {
                var name = string.IsNullOrEmpty(model.DisplayName) ? model.AssetName : model.DisplayName;
                var relative = !skipped && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    ? path.Substring(prefix.Length) : path;
                var row = new ListViewItem(new[] { name, scope, relative }) { ToolTipText = name + "\n" + path };
                if (skipped) row.ForeColor = list.BackColor == UiTheme.Card ? Color.Firebrick : Color.LightSalmon;
                list.Items.Add(row);
            }
        }

        private bool CurrentLibrary(string root)
        {
            return !_closing && !IsDisposed && Directory.Exists(root) &&
                string.Equals(root, OutputPath, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetFullPath(root), _libraryRoot, StringComparison.OrdinalIgnoreCase);
        }

        private async void BtnDelete_Click(object sender, EventArgs e)
        {
            if (_busy || _scanning || _deleting) return;
            var batch = gallery.Batch;
            bool oneForm = batch == null && _selectedModel != null && _selectedModel.Forms != null;
            ModelInfo[] models;
            if (batch != null)
                models = _lvModels.Items.Cast<ListViewItem>().Select(row => (ModelInfo)row.Tag).Where(batch.Contains).ToArray();
            else
            {
                if (_selectedModel == null || _lvModels.SelectedItems.Count != 1 ||
                    _lvModels.SelectedItems[0].Tag != _selectedModel) return;
                models = new[] { oneForm ? ActiveModel : _selectedModel };
            }
            if (models.Length == 0) return;
            string root = OutputPath;
            if (!CurrentLibrary(root))
            {
                _lblStatus.Text = "输出目录已更改，请刷新皮肤库后重新选择。";
                return;
            }
            _deleting = true;
            UpdateButtonsState();
            bool attempted = false;
            string result = "";
            try
            {
                using (var dialog = new RemovalDialog(this, root, models, oneForm))
                {
                    dialog.ShowDialog(this);
                    if (!dialog.Attempted) return;
                    attempted = true;
                    var plan = dialog.Plan;
                    if (dialog.Error != null) result = dialog.Error;
                    else
                        result = "已移除 " + plan.Ready.Count + " 项已解包资源" +
                        (plan.Skipped.Count == 0 ? "" : "，跳过 " + plan.Skipped.Count + " 项，详见运行日志");
                    foreach (var item in plan.Skipped) AppendLogLine("[跳过] " + item.Key.AssetName + "  " + item.Value, true);
                }
            }
            catch (Exception ex) { result = ex.Message; }
            finally
            {
                _deleting = false;
                if (!_closing && !IsDisposed) UpdateButtonsState();
            }
            if (_closing || IsDisposed) return;
            AppendLogLine("[删除] " + result, true);
            if (attempted)
            {
                SetBatch(false);
                if (!await RefreshModelsAsync()) return;
            }
            if (!_closing && !IsDisposed) _lblStatus.Text = result.Replace("\n", "  ");
        }

        private void BtnOpenModelFolder_Click(object sender, EventArgs e)
        {
            ModelInfo m = ActiveModel;
            if (m != null && File.Exists(m.JsonPath)) ShellSelectFile(m.JsonPath);
        }

        private void BtnCopyJson_Click(object sender, EventArgs e)
        {
            ModelInfo m = ActiveModel;
            if (m == null) return;
            try
            {
                Clipboard.SetText(m.JsonPath);
                AppendLogLine("已复制资源路径：" + m.JsonPath, true);
                _lblStatus.Text = "已复制资源路径";
            }
            catch (Exception ex)
            {
                ShowError("\u590D\u5236\u5931\u8D25\uFF1A" + ex.Message);
            }
        }

        private static string GetInitialDir(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (Directory.Exists(path)) return path;
                string parent = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) return parent;
                while (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) parent = Path.GetDirectoryName(parent);
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) return parent;
            }
            catch { }
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        private void ShellOpenFolder(string folder)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "explorer.exe";
                psi.Arguments = "\"" + folder + "\"";
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }

        private void ShellSelectFile(string file)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "explorer.exe";
                psi.Arguments = "/select,\"" + file + "\"";
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }

        private void ShowError(string message)
        {
            MessageBox.Show(this, message, "碧蓝立绘工坊", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    internal sealed class BufferedListView : ListView
    {
        public BufferedListView()
        {
            DoubleBuffered = true;
        }
    }

    public sealed class SettingsForm : Form
    {
        private TextBox _txtCli;
        private readonly CheckBox updateLive = new CheckBox();
        public bool UpdateLive { get { return updateLive.Checked; } }
        private readonly CheckBox imageSearch = new CheckBox();
        public bool EnableImageSearch { get { return imageSearch.Checked; } }
        private readonly CheckBox detail = new CheckBox();
        public bool EnableDetail { get { return detail.Checked; } }
        private readonly CheckBox ai = new CheckBox();
        private readonly TextBox engine = new TextBox();
        private readonly CheckBox anime = new CheckBox { Name = "EnableRealEsrgan" };
        private readonly TextBox animePath = new TextBox { ReadOnly = true, Name = "RealEsrganPath" };
        public bool EnableRealEsrgan { get { return anime.Checked; } }
        public string RealEsrganPath { get { return animePath.Text.Trim(); } }
        public bool EnableAi { get { return ai.Checked; } }
        public string EnginePath { get { return engine.Text.Trim().Trim('"'); } }
        public string CliPath { get; private set; }


        public SettingsForm(AppConfig config)
        {
            AppBrand.ApplyWindowIcon(this);
            CliPath = config.CliPath ?? "";
            Text = "\u8BBE\u7F6E";
            BackColor = UiTheme.Card;
            Font = UiTheme.F(9F, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            UiTheme.FitWindow(this, 800, 588, 800, 568, false);
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.BackColor = UiTheme.Card;
            t.ColumnCount = 3;
            t.RowCount = 14;
            t.Padding = PreviewTheme.Insets(this, 18, 16, 18, 12);
            t.Margin = new Padding(0);
            int labelWidth = Math.Max(TextRenderer.MeasureText("AssetStudioModCLI", Font).Width,
                TextRenderer.MeasureText("Waifu2x 引擎", Font).Width);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelWidth + PreviewTheme.Px(this, 12)));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 38)));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 40)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 38)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 38)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 44)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 38)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 37)));
            foreach (int height in new[] { 36, 38, 40 })
                t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, height)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 34)));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 38)));

            Label l1 = new Label();
            l1.Text = "AssetStudioModCLI";
            l1.TextAlign = ContentAlignment.MiddleLeft;
            l1.Dock = DockStyle.Fill;
            l1.Margin = new Padding(0);
            l1.Font = UiTheme.F(9F, FontStyle.Regular);
            _txtCli = new TextBox();
            _txtCli.Dock = DockStyle.Fill;
            _txtCli.BorderStyle = BorderStyle.FixedSingle;
            _txtCli.Font = UiTheme.F(9F, FontStyle.Regular);
            _txtCli.Margin = PreviewTheme.Insets(this, 3, 7, 6, 7);
            _txtCli.Text = CliPath;
            FlowLayoutPanel cliButtons = new FlowLayoutPanel();
            cliButtons.AutoSize = true;
            cliButtons.WrapContents = false;
            cliButtons.BackColor = UiTheme.Card;
            cliButtons.Margin = new Padding(0);
            cliButtons.Padding = new Padding(0);
            Button btnCliBrowse = UiTheme.MakeButton("\u6D4F\u89C8\u2026", false, 70, 28);
            Button btnCliBundled = UiTheme.MakeButton("\u4F7F\u7528\u5185\u7F6E", false, 82, 28);
            btnCliBrowse.Click += delegate
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = "\u9009\u62E9 AssetStudioModCLI.exe";
                    dlg.Filter = "AssetStudioModCLI.exe|AssetStudioModCLI.exe|\u53EF\u6267\u884C\u6587\u4EF6 (*.exe)|*.exe|\u6240\u6709\u6587\u4EF6 (*.*)|*.*";
                    dlg.CheckFileExists = true;
                    dlg.InitialDirectory = GetDir(_txtCli.Text.Trim());
                    if (dlg.ShowDialog(this) == DialogResult.OK) _txtCli.Text = dlg.FileName;
                }
            };
            btnCliBundled.Click += delegate { _txtCli.Text = AppPaths.BundledCliPath; };
            cliButtons.Controls.Add(btnCliBrowse);
            cliButtons.Controls.Add(btnCliBundled);

            Label hint = new Label();
            hint.Text = "已内置 Live2D 和 Spine 4.3 窗口预览。移动程序时请一并保留 tools 文件夹。";
            hint.AutoSize = false;
            hint.Dock = DockStyle.Fill;
            hint.ForeColor = UiTheme.Muted;
            hint.Font = UiTheme.F(8.3F, FontStyle.Regular);
            hint.Margin = PreviewTheme.Insets(this, 0, 2, 0, 0);
            hint.TextAlign = ContentAlignment.MiddleLeft;

            FlowLayoutPanel bottom = new FlowLayoutPanel();
            bottom.Dock = DockStyle.Fill;
            bottom.FlowDirection = FlowDirection.RightToLeft;
            bottom.WrapContents = false;
            bottom.BackColor = UiTheme.Card;
            bottom.Margin = new Padding(0);
            bottom.Padding = new Padding(0);
            Button btnOk = UiTheme.MakeButton("\u786E\u5B9A", true, 88, 30);
            Button btnCancel = UiTheme.MakeButton("\u53D6\u6D88", false, 78, 30);
            btnOk.Margin = PreviewTheme.Insets(this, 8, 3, 0, 0);
            btnCancel.Margin = PreviewTheme.Insets(this, 0, 3, 0, 0);
            bottom.Controls.Add(btnOk);
            bottom.Controls.Add(btnCancel);
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            btnOk.Click += BtnOk_Click;
            AcceptButton = btnOk;
            CancelButton = btnCancel;

            t.Controls.Add(l1, 0, 0);
            t.Controls.Add(_txtCli, 1, 0);
            cliButtons.Anchor = AnchorStyles.Left;
            t.Controls.Add(cliButtons, 2, 0);
            t.Controls.Add(hint, 0, 1);
            t.SetColumnSpan(hint, 3);
            updateLive.Text = "启动时自动更新 Live2D 配置（GitHub 国服数据，每 12 小时检查一次）";
            updateLive.Checked = !config.OfflineLiveConfig;
            updateLive.AutoSize = true;
            updateLive.Anchor = AnchorStyles.Left;
            t.Controls.Add(updateLive, 0, 2);
            t.SetColumnSpan(updateLive, 3);
            detail.Text = "Live2D 细节增强（重新打开预览后生效，生成 AI 贴图可能会使磁盘占用过大）";
            detail.Anchor = AnchorStyles.Left;
            detail.AutoSize = true;
            detail.Checked = config.LiveDetailEnhancement;
            t.Controls.Add(detail, 0, 3);
            t.SetColumnSpan(detail, 3);
            ai.Text = "实验性功能  ·  使用 Live2D 离线 AI 贴图";
            ai.Anchor = AnchorStyles.Left;
            ai.AutoSize = true;
            ai.Checked = config.ExperimentalAiTextures;
            t.Controls.Add(ai, 0, 4);
            t.SetColumnSpan(ai, 2);
            var address = new TextBox { Name = "WaifuDownload", AccessibleName = "Waifu2x Windows 下载网址",
                ReadOnly = true, Multiline = true, WordWrap = true, BorderStyle = BorderStyle.None,
                BackColor = UiTheme.Card, ForeColor = UiTheme.TextColor, Dock = DockStyle.Fill,
                Margin = PreviewTheme.Insets(this, 3, 2, 3, 0), Text = ExperimentalAi.DownloadUrl };
            var copyUrl = UiTheme.MakeButton("复制网址", false, 120, 28);
            copyUrl.Name = "WaifuCopy";
            copyUrl.Click += delegate {
                try { Clipboard.SetText(address.Text); copyUrl.Text = "已复制"; }
                catch (Exception) { address.Focus(); address.SelectAll(); }
            };
            t.Controls.Add(copyUrl, 2, 4);
            t.Controls.Add(address, 0, 5);
            t.SetColumnSpan(address, 3);
            var label = new Label { Text = "Waifu2x 引擎", Anchor = AnchorStyles.Left, AutoSize = true };
            t.Controls.Add(label, 0, 6);
            engine.Text = config.Waifu2xPath ?? "";
            engine.ReadOnly = true;
            engine.Dock = DockStyle.Fill;
            engine.Margin = _txtCli.Margin;
            engine.BorderStyle = BorderStyle.FixedSingle;
            t.Controls.Add(engine, 1, 6);
            var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            var browse = UiTheme.MakeButton("选择…", false, 70, 28);
            var clear = UiTheme.MakeButton("清除路径", false, 82, 28);
            browse.Click += delegate {
                using (var dlg = new OpenFileDialog { Title = "选择解压后的官方命令行引擎",
                    Filter = "Waifu2x|" + ExperimentalAi.FileName, InitialDirectory = GetDir(EnginePath),
                    CheckFileExists = true, RestoreDirectory = true })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    string error = ExperimentalAi.Validate(dlg.FileName);
                    if (error != null) { MessageBox.Show(this, error, "无法使用引擎"); return; }
                    engine.Text = dlg.FileName;
                }
            };
            clear.Click += delegate { engine.Clear(); };
            tools.Controls.AddRange(new Control[] { browse, clear });
            tools.Anchor = copyUrl.Anchor = AnchorStyles.Left;
            t.Controls.Add(tools, 2, 6);
            var note = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = UiTheme.Muted, Margin = Padding.Empty };
            t.Controls.Add(note, 0, 7);
            t.SetColumnSpan(note, 3);
            Action refreshAi = delegate {
                label.Enabled = engine.Enabled = tools.Enabled = ai.Checked;
                clear.Enabled = EnginePath.Length > 0;
                note.Text = !ai.Checked ? "关闭后保留已有 AI 贴图和引擎路径。内置细节增强无需下载引擎。"
                    : EnginePath.Length == 0 ? "开启细节增强可读取已有贴图。生成新贴图请下载 Windows 版，完整解压后选择引擎。"
                    : ExperimentalAi.Validate(EnginePath) ?? "重新打开 Live2D 预览，在「画面」中手动生成。4× 占用较多显存和磁盘空间。";
            };
            engine.TextChanged += delegate { refreshAi(); };
            ai.CheckedChanged += delegate { refreshAi(); };
            refreshAi();
            anime.Text = "实验性功能  ·  启用 Real-ESRGAN Anime 6B 超分（静态立绘与 Live2D）";
            anime.Checked = config.ExperimentalRealEsrgan;
            anime.AutoSize = true;
            anime.Anchor = AnchorStyles.Left;
            t.Controls.Add(anime, 0, 8);
            t.SetColumnSpan(anime, 3);
            t.Controls.Add(new Label { Text = "Real-ESRGAN 引擎", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 9);
            animePath.Text = config.RealEsrganPath ?? "";
            animePath.Dock = DockStyle.Fill;
            animePath.Margin = _txtCli.Margin;
            animePath.BorderStyle = BorderStyle.FixedSingle;
            t.Controls.Add(animePath, 1, 9);
            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Left };
            var choose = UiTheme.MakeButton("选择…", false, 70, 28);
            var bundled = UiTheme.MakeButton("使用内置", false, 82, 28);
            bundled.Name = "BundledRealEsrgan";
            var remove = UiTheme.MakeButton("清除", false, 62, 28);
            actions.Controls.AddRange(new Control[] { choose, bundled, remove });
            t.Controls.Add(actions, 2, 9);
            var state = new Label { Name = "RealEsrganStatus", Dock = DockStyle.Fill, ForeColor = UiTheme.Muted,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
            t.Controls.Add(state, 0, 10);
            t.SetColumnSpan(state, 3);
            Action refreshAnime = delegate {
                actions.Enabled = animePath.Enabled = anime.Checked;
                remove.Enabled = RealEsrganPath.Length > 0;
                state.Text = !anime.Checked ? "关闭后隐藏预览中的 Real-ESRGAN 选项，已有缓存不受影响。静态立绘内置 Real-CUGAN 始终可用。"
                    : ExperimentalAi.ValidateRealEsrgan(RealEsrganPath.Length == 0 ? AppPaths.BundledRealEsrganPath : RealEsrganPath)
                        ?? "已就绪（realesrgan-x4plus-anime）。静态立绘「AI 超分」菜单与 Live2D「画面」菜单均可选用。";
                if (RealEsrganPath.Length == 0) state.Text += " 路径留空自动使用内置。";
            };
            choose.Click += delegate {
                using (var dlg = new OpenFileDialog { Filter = "Real-ESRGAN|" + ExperimentalAi.RealEsrganFileName,
                    InitialDirectory = GetDir(RealEsrganPath), CheckFileExists = true, RestoreDirectory = true })
                    if (dlg.ShowDialog(this) == DialogResult.OK) animePath.Text = dlg.FileName;
            };
            bundled.Click += delegate { animePath.Clear(); refreshAnime(); };
            remove.Click += delegate { animePath.Clear(); };
            anime.CheckedChanged += delegate { refreshAnime(); };
            animePath.TextChanged += delegate { refreshAnime(); };
            refreshAnime();
            imageSearch.Text = "实验性功能  ·  以图搜角色";
            imageSearch.Anchor = AnchorStyles.Left;
            imageSearch.AutoSize = true;
            imageSearch.Checked = config.ExperimentalImageSearch;
            t.Controls.Add(imageSearch, 0, 11);
            t.SetColumnSpan(imageSearch, 3);
            var imageNote = new Label { Dock = DockStyle.Fill, AutoSize = true, MinimumSize = new Size(0, PreviewTheme.Px(this, 34)), ForeColor = UiTheme.Muted,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
            t.Controls.Add(imageNote, 0, 12);
            t.SetColumnSpan(imageNote, 3);
            Action updateImageNote = delegate {
                string missing = imageSearch.Checked ? ImageSearch.Missing() : null;
                imageNote.Text = missing == null ? "开启后在皮肤库「工具」中使用。仅本地查找相似候选，换装和裁剪图容易误判。"
                    : missing + "。" + ImageSearch.Setup;
            };
            imageSearch.CheckedChanged += delegate { updateImageNote(); };
            updateImageNote();
            t.Controls.Add(bottom, 0, 13);
            t.SetColumnSpan(bottom, 3);
            Controls.Add(t);
        }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            string cli = _txtCli.Text.Trim().Trim('"');
            if (!string.IsNullOrEmpty(cli) && !File.Exists(AppPaths.ResolveCli(cli)))
            {
                DialogResult r = MessageBox.Show(this, "\u6307\u5B9A\u7684 AssetStudioModCLI.exe \u4E0D\u5B58\u5728\uFF1A\n" + cli + "\n\n\u4ECD\u8981\u4FDD\u5B58\u5417\uFF1F", "\u8BBE\u7F6E", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return;
            }
            CliPath = cli;
            DialogResult = DialogResult.OK;
            Close();
        }

        private static string GetDir(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path))
                {
                    if (Directory.Exists(path)) return path;
                    string parent = Path.GetDirectoryName(path);
                    while (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) parent = Path.GetDirectoryName(parent);
                    if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) return parent;
                }
            }
            catch { }
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
    }

    public sealed class HelpForm : Form
    {
        private const string HelpText =
            "碧蓝立绘工坊 v1.0.0\n\n" +
            "一、准备游戏资源\n" +
            "先设置输出目录，点击右上角“自动查找”，选择来源，输入舰船、皮肤或资源名，勾选后点击“解包所选”。\n" +
            "有本地碧蓝WIKI 数据时，直接输入完整角色标签，如「米白色」。空格可组合条件，如「海风 米白色」。加 # 只查标签。\n" +
            "程序查找 MuMu、已连接的安卓设备和电脑上的常用目录，也可点击“指定目录”搜索下级文件夹。\n" +
            "安卓设备需要启用并授权 ADB 调试。MuMu 正在启动时程序会等待自动连接，仍未找到请在进入桌面后点“重新查找”。程序只临时复制选中资源和按名称匹配的关联文件。\n" +
            "如果已经复制过 AssetBundles，也可直接把目录拖入主窗口。\n" +
            "国服安卓常见位置为 Android/data/com.bilibili.azurlane/files/AssetBundles/。\n" +
            "选择整个目录可一次处理各类立绘。只选一个分类文件夹或文件时，仅处理所选资源。\n" +
            "也可以拖入含资源的 ZIP 或 APK。安装包中可能只包含部分皮肤。\n\n" +
            "二、导出皮肤\n" +
            "点击“手动解包”，选择“全部皮肤”，指定资源目录以外的输出位置，然后点“开始解包”。\n" +
            "• painting → PaintingOutput，重建透明 PNG。请保留同级的 paintings、paintingface 和贴图依赖。\n" +
            "• 勾选“表情差分”会额外合成可用的表情（文件名带 _face_）。有表情资源时默认导出互动贴片，整图差分需勾选。\n" +
            "• spinepainting → SpineOutput，导出骨架、图集描述与贴图。请一并保留同名的 _res 资源包。\n" +
            "• live2d → Live2DOutput，导出模型、贴图和动作。仅需这类资源时可选“仅 Live2D”。\n" +
            "自动查找中可直接搜索 L2D 或选择 Live2D 类型。遇到缺少 Unity 版本的包时，程序会自动以兼容模式重试。\n" +
            "双形态包括 Live2D 配动态立绘、两份可切换的动态立绘。勾选一次解包两边，详情和预览窗口都能切换。\n" +
            "分组、按文件名关联、贝塞尔和 AnimationClip 选项用于 Live2D。\n" +
            "再次运行可跳过已有文件。需更新已有皮肤时勾选“覆盖已有”。\n\n" +
            "三、查看结果\n" +
            "皮肤库单击卡片选中，双击卡片或详情图片预览。自动查找单击勾选，双击卡片右下角预览。\n" +
            "直接勾选卡片复选框可多选（同时预览或批量删除），列表模式支持 Shift 连选，Ctrl+A 全选当前结果，Esc 清除勾选。点“删除所选”或按 Delete，核对清单后一次确认。批量按整张卡处理，双形态包含两份资源。立绘和表情按单张处理。\n" +
            "列表显示输出目录中识别到的全部资源。搜索资源名、舰船、皮肤名或类型，双击定位文件。\n" +
            "静态立绘和表情可在软件内预览，按住 Shift 点击预览可尝试用系统看图程序打开。动态立绘请点击“预览动态立绘”，支持 Spine 4.3 骨架。\n" +
            "切换画面时触点暂时隐藏，等四角星重新出现后，点击它继续互动。\n" +
            "点击“预览 Live2D”可独立播放模型。下拉选择动作，空格暂停或继续，滚轮缩放，左键平移，Esc 关闭。\n" +
            "在四角星圆点内点击或开始拖动。“语音与互动”可切换誓约语音、编辑触点或绑定动作。在设置中勾选“Live2D 细节增强”后重新打开预览，解包原图保持不变。\n" +
            "Live2D 与 Spine 预览组件位于 tools\\PreviewRuntime；发行包首次启动会自动从 Live2DCubismCore.zip 提取 64 位 Live2D 核心，源码构建请按 README.md 与 docs\\THIRD_PARTY_NOTICES.md 自行准备。\n\n" +
            "四、排查缺失的皮肤\n" +
            "运行日志会显示每类资源的处理结果。请核对本地资源是否下载完整，尤其是 _tex 和表情依赖。\n" +
            "静态立绘失败的文件名及原因记录在 PaintingOutput 下的 painting-errors.log 中。\n" +
            "请保留 tools 中的运行环境。系统需要 Windows x64 和 .NET Framework 4.8。\n\n" +
            "五、数据说明\n" +
            "\u4E2D\u6587\u8230\u8239/\u76AE\u80A4\u540D\u6620\u5C04\u6765\u81EA\u5F00\u6E90\u9879\u76EE AzurLanePaintingLocalization\n" +
            "\uFF08https://github.com/OSSSY152/AzurLanePaintingLocalization\uFF09\uFF0C\u4EC5\u7528\u4E8E\u672C\u5730\u663E\u793A\u3002\n" +
            "\u672A\u6536\u5F55\u7684\u65B0\u89D2\u8272\u4F1A\u663E\u793A\u8D44\u6E90\u540D\u6216\u6309\u8230\u8239\u540D\u7C97\u5339\u914D\u3002\n" +
            "\u5982\u4E0D\u9700\u8981\u53EF\u5220\u9664 data\\names.json\uFF1B\u5220\u9664\u540E\u4E0D\u5F71\u54CD\u89E3\u5305\u548C\u9884\u89C8\u3002\n\n" +
            "六、加载素材与开源许可声明\n" +
            LoadingArt.NoticeSummary + "\n" +
            "完整第三方组件与许可清单请参阅 docs\\THIRD_PARTY_NOTICES.md。\n\n" +
            "\u672C\u5DE5\u5177\u4EC5\u7528\u4E8E\u4E2A\u4EBA\u5B66\u4E60\u3001\u5907\u4EFD\u4E0E\u7814\u7A76\uFF0C\u8BF7\u52FF\u91CD\u65B0\u53D1\u5E03\u6E38\u620F\u8D44\u6E90\u3002\n";

        public HelpForm()
        {
            AppBrand.ApplyWindowIcon(this);
            Text = "\u4F7F\u7528\u8BF4\u660E";
            BackColor = UiTheme.Card;
            Font = UiTheme.F(9F, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            UiTheme.FitWindow(this, 780, 600, 400, 200, false);
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = UiTheme.Card;
            root.ColumnCount = 1;
            root.RowCount = 2;
            root.Margin = new Padding(0);
            root.Padding = new Padding(0);
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, PreviewTheme.Px(this, 48)));

            TextBox tb = new TextBox();
            tb.Multiline = true;
            tb.ReadOnly = true;
            tb.ScrollBars = ScrollBars.Vertical;
            tb.WordWrap = true;
            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = UiTheme.Card;
            tb.ForeColor = UiTheme.TextColor;
            tb.Font = UiTheme.F(9F, FontStyle.Regular);
            tb.Dock = DockStyle.Fill;
            tb.Text = HelpText.Replace("\n", Environment.NewLine);
            tb.Margin = new Padding(0);
            Panel container = new Panel();
            container.Dock = DockStyle.Fill;
            container.BackColor = UiTheme.Card;
            container.Padding = PreviewTheme.Insets(this, 18, 14, 18, 6);
            container.Margin = new Padding(0);
            container.Controls.Add(tb);

            FlowLayoutPanel bottom = new FlowLayoutPanel();
            bottom.Dock = DockStyle.Fill;
            bottom.FlowDirection = FlowDirection.RightToLeft;
            bottom.WrapContents = false;
            bottom.BackColor = UiTheme.Card;
            bottom.Padding = PreviewTheme.Insets(this, 0, 9, 14, 0);
            bottom.Margin = new Padding(0);
            Button close = UiTheme.MakeButton("\u5173\u95ED", true, 88, 30);
            close.Click += delegate { Close(); };
            bottom.Controls.Add(close);

            root.Controls.Add(container, 0, 0);
            root.Controls.Add(bottom, 0, 1);
            Controls.Add(root);
            CancelButton = close;
        }
    }
}
