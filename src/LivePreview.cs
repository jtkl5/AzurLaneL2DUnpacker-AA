using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using CancellationToken = System.Threading.CancellationToken;
using CancellationTokenSource = System.Threading.CancellationTokenSource;

namespace AzurLaneL2D
{
    internal sealed class PreviewButton : Button
    {
        internal string Icon;
        internal bool AccentTint, IconOnly, Segment;
        private readonly bool primary;
        private bool hover, pressed;
        private readonly StateTransition transition;
        internal PreviewButton(string icon, string text, bool accent)
        {
            transition = new StateTransition(this);
            Icon = icon;
            Text = text;
            primary = accent;
            Height = Px(32);
            Font = UiTheme.F(9F, FontStyle.Regular);
            Cursor = Cursors.Hand;
            Margin = new Padding(2, 0, 2, 0);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            SetStyle(PreviewTheme.PaintStyles, true);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; transition.Set(hover, pressed); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = pressed = false; transition.Set(hover, pressed); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = e.Button == MouseButtons.Left; transition.Set(hover, pressed); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; transition.Set(hover, pressed); base.OnMouseUp(e); }
        private int Px(int dip) { return PreviewTheme.Px(this, dip); }

        private Rectangle Square(int left, int side)
        {
            return new Rectangle(left, (Height - side) / 2, side, side);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent == null ? PreviewTheme.BarBg : Parent.BackColor);
            float h = transition.Hot, p = transition.Active;
            Color fill = !Enabled ? PreviewTheme.WinBg : PreviewTheme.LerpColor(
                PreviewTheme.LerpColor(PreviewTheme.CardBg, PreviewTheme.CardHover, h), PreviewTheme.AccentSoft, p);
            Color edge = !Enabled ? PreviewTheme.BorderSubtle :
                PreviewTheme.LerpColor(PreviewTheme.BorderMid, PreviewTheme.AccentBorder, h);
            Color ink = Enabled ? PreviewTheme.InkPrimary : PreviewTheme.InkMuted;
            Color accent = Enabled ? PreviewTheme.Accent : PreviewTheme.InkMuted;
            if (primary)
            {
                fill = !Enabled ? PreviewTheme.BorderMid : PreviewTheme.LerpColor(
                    PreviewTheme.LerpColor(PreviewTheme.Accent, PreviewTheme.AccentLight, h), Color.FromArgb(20, 98, 198), p);
                edge = fill;
                ink = Color.White;
            }
            else if (AccentTint && Enabled)
            {
                fill = PreviewTheme.LerpColor(PreviewTheme.LerpColor(PreviewTheme.AccentSoft,
                    Color.FromArgb(212, 232, 255), h), Color.FromArgb(196, 223, 252), p);
                edge = PreviewTheme.AccentBorder;
                ink = accent;
            }
            if (Icon == "fullscreen" && primary && Enabled)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var bounds = Rectangle.Inflate(ClientRectangle, -Px(2), -Px(2));
                Color start = PreviewTheme.LerpColor(Color.FromArgb(28, 118, 226), Color.FromArgb(11, 86, 194), p);
                Color end = PreviewTheme.LerpColor(Color.FromArgb(56, 152, 248), Color.DeepSkyBlue, h);
                using (var shape = PreviewTheme.RoundedRect(bounds, bounds.Height / 2))
                using (var brush = new LinearGradientBrush(bounds, start, end, 12f))
                using (var glow = new Pen(Color.FromArgb((int)(70 * h), end), Px(4)))
                {
                    g.DrawPath(glow, shape);
                    g.FillPath(brush, shape);
                }
            }
            else PreviewTheme.Box(g, ClientRectangle, Px(Segment ? 5 : 8), fill, edge, Segment ? 0 : 1);

            bool text = !IconOnly && Text.Length > 0;
            int side = Px(primary || Icon == "restart" ? 18 : 16);
            Rectangle icon = Square((Width - side) / 2, side);
            Rectangle label = ClientRectangle;
            if (Icon == "quality" || Icon == "rate")
            {
                bool rate = Icon == "rate";
                bool tight = rate && Width <= Px(84);
                int pad = Px(tight ? 5 : 8);
                int arrow = Px(tight ? 10 : 12);
                side = Px(rate ? 6 : 16);
                icon = Square(text ? pad : (Width - side) / 2, side);
                if (rate)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var dot = new SolidBrush(Enabled ? PreviewTheme.Teal : PreviewTheme.InkMuted))
                        g.FillEllipse(dot, icon);
                }
                else PreviewTheme.DrawSpark(g, icon, accent);
                if (text)
                {
                    int right = Width - pad - arrow;
                    PreviewTheme.DrawTriangle(g, Square(right, arrow),
                        Enabled ? PreviewTheme.InkSecondary : PreviewTheme.InkMuted, ArrowDirection.Down);
                    label = Rectangle.FromLTRB(icon.Right + Px(2), 0, right - Px(1), Height);
                }
            }
            else
            {
                if (text && (Icon == "switch" || Icon == "fullscreen" || Icon == "restart"))
                {
                    int gap = Px(4);
                    int width = TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, int.MaxValue), PreviewTheme.LabelFlags).Width;
                    icon.X = Math.Max(Px(3), (Width - side - gap - width) / 2);
                    label = Rectangle.FromLTRB(icon.Right + gap, 0, Width - Math.Max(0, icon.X - Px(2)), Height);
                }
                switch (Icon)
                {
                    case "play": PreviewTheme.DrawPlay(g, icon, ink); break;
                    case "pause": PreviewTheme.DrawPause(g, icon, ink); break;
                    case "restart": PreviewTheme.DrawReplay(g, icon, accent); break;
                    case "switch": PreviewTheme.DrawSwitch(g, icon, accent); break;
                    case "contrast": PreviewTheme.DrawContrast(g, icon, accent); break;
                    case "more": PreviewTheme.DrawDots(g, icon, ink); break;
                    case "fullscreen": PreviewTheme.DrawFullscreen(g, icon, ink); break;
                    case "fit": if (!text) PreviewTheme.DrawFullscreen(g, icon, accent); else ink = accent; break;
                    case "minus": PreviewTheme.DrawMinus(g, icon, ink); break;
                    case "plus": PreviewTheme.DrawPlus(g, icon, ink); break;
                    case "entry": ink = PreviewTheme.LerpColor(ink, accent, h); break;
                }
            }
            if (text) TextRenderer.DrawText(g, Text, Font, label, ink, PreviewTheme.LabelFlags | TextFormatFlags.HorizontalCenter);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -Px(3), -Px(3)), ink, fill);
        }
    }

    internal sealed class TimeReadoutLabel : Label
    {
        private readonly Font currentFont = UiTheme.F(9F, FontStyle.Bold);
        private int reservedWidth;

        internal int RequiredWidth
        {
            get
            {
                int width = TextRenderer.MeasureText(Text, currentFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                int template = TextRenderer.MeasureText("00.0 / 00.0s", currentFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                reservedWidth = Math.Max(reservedWidth, Math.Max(width, template) + PreviewTheme.Px(this, 12));
                return reservedWidth;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int slash = Text.IndexOf('/');
            if (slash < 0) { base.OnPaint(e); return; }
            string total = Text.Substring(slash);
            TextFormatFlags flags = PreviewTheme.LabelFlags | TextFormatFlags.Right;
            int width = TextRenderer.MeasureText(e.Graphics, total, Font, new Size(int.MaxValue, int.MaxValue), flags).Width + 2;
            int split = Math.Max(0, Width - width);
            TextRenderer.DrawText(e.Graphics, total, Font, new Rectangle(split, 0, width, Height), PreviewTheme.InkSecondary, flags);
            TextRenderer.DrawText(e.Graphics, Text.Substring(0, slash).TrimEnd(), currentFont,
                new Rectangle(0, 0, Math.Max(0, split - PreviewTheme.Px(this, 4)), Height), PreviewTheme.InkPrimary, flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) currentFont.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class PlusPreviewForm : Form
    {
        internal bool StartImmersive = false;
        private LivePreviewForm active;
        internal int FormIndex, FormCount;
        private readonly string firstPath;
        private string currentPath;
        private string alternatePath;
        internal string PartnerPath = null;
        private string originalPath,originalAlternate;
        private bool partnerActive;
        private int switchVersion;
        private CancellationTokenSource switchCancel;
        private LoadingFadeCover switchCover;

        public PlusPreviewForm(string path, string alternate)
        {
            AppBrand.ApplyWindowIcon(this);
            firstPath = currentPath = path;
            alternatePath = alternate;
            BackColor = PreviewTheme.StageLight;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            LivePreviewForm.SizeForDesktop(this);
            Text = SkinPairs.Label;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (ClientSize.Width > 0 && ClientSize.Height > 0)
                LoadingArt.DrawStageBackdrop(e.Graphics, ClientRectangle, false);
        }

        private bool initialViewStarted;

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (initialViewStarted || IsDisposed || Disposing) return;
            initialViewStarted = true;
            originalPath=currentPath;
            originalAlternate=alternatePath;
            OpenViewAsync(currentPath, alternatePath, false, OpeningMode.InitialOpen);
        }

        private void SwitchView()
        {
            if (switchCancel != null || UseWaitCursor) return;
            if (Visible && IsHandleCreated) OpenViewAsync(alternatePath, currentPath, false, OpeningMode.FormSwitch);
            else OpenView(alternatePath, currentPath, false, OpeningMode.FormSwitch);
        }

        private void SwitchForm()
        {
            if(PartnerPath==null || switchCancel != null || UseWaitCursor) return;
            if(!partnerActive) { originalPath=currentPath; originalAlternate=alternatePath; }
            string path = partnerActive ? originalPath : PartnerPath;
            string alternate = partnerActive ? originalAlternate : null;
            if (Visible && IsHandleCreated) OpenViewAsync(path, alternate, !partnerActive, OpeningMode.FormSwitch);
            else OpenView(path, alternate, !partnerActive, OpeningMode.FormSwitch);
        }

        private LivePreviewForm CreateView(string path, string alternate, bool partner, OpeningMode mode)
        {
            var next = new LivePreviewForm(path, alternate == null ? null : (Action)SwitchView)
            {
                Opening = mode,
                FormCount = alternate != null || PartnerPath != null ? 2 : 0,
                FormIndex = alternate == null && PartnerPath == null ? 0 :
                    partner || alternate != null && !string.Equals(path, firstPath, StringComparison.OrdinalIgnoreCase) ? 2 : 1,
                AlternateName = alternate == null ? null : Path.GetFileNameWithoutExtension(alternate).Replace(".model3", ""),
                StartImmersive = active == null && StartImmersive,
                TopLevel = false, FormBorderStyle = FormBorderStyle.None, MinimumSize = Size.Empty,
                Dock = DockStyle.Fill
            };
            if (PartnerPath != null)
            {
                next.ChangeForm = SwitchForm;
                next.PartnerName = Path.GetFileNameWithoutExtension(partner ? originalPath : PartnerPath).Replace(".model3", "");
            }
            next.SetSwitchEnabled(false);
            return next;
        }

        private void ActivateView(LivePreviewForm next, string path, string alternate, bool partner)
        {
            if (active != null) active.Dispose();
            active = next;
            FormIndex = next.FormIndex;
            FormCount = next.FormCount;
            next.SetSwitchEnabled(true);
            currentPath = path;
            alternatePath = alternate;
            partnerActive = partner;
            Text = (alternate == null && PartnerPath == null ? "" : SkinPairs.Label + "   ·   ") + active.Text;
            if (next.DeferShownLoad) next.CompleteInteractiveStartup();
            active.Focus();
        }

        private void OpenView(string path, string alternate, bool partner, OpeningMode mode)
        {
            UseWaitCursor = true;
            LivePreviewForm next = null;
            try
            {
                // Keep the current view available until the replacement has loaded its textures.
                next = CreateView(path, alternate, partner, mode);
                Controls.Add(next);
                next.LoadModel();
                next.Show();
                next.BringToFront();
                ActivateView(next, path, alternate, partner);
            }
            catch (Exception ex)
            {
                if (next != null) next.Dispose();
                MessageBox.Show(this, ex.Message, "切换预览失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                if (active == null) Close();
            }
            finally { UseWaitCursor = false; }
        }

        private void CancelSwitch()
        {
            if (switchCover != null) { switchCover.Dispose(); switchCover = null; }
            if (switchCancel == null) return;
            switchCancel.Cancel();
            switchCancel.Dispose();
            switchCancel = null;
        }

        private async void OpenViewAsync(string path, string alternate, bool partner, OpeningMode mode)
        {
            int version = ++switchVersion;
            CancelSwitch();
            if (active != null) active.SetSwitchEnabled(false);
            switchCancel = new CancellationTokenSource();
            CancellationToken token = switchCancel.Token;
            LivePreviewForm next = null;
            try
            {
                next = CreateView(path, alternate, partner, mode);
                next.DeferShownLoad = true;
                Controls.Add(next);
                next.Show();
                if (active != null && active.Visible && !token.IsCancellationRequested)
                {
                    // Blend the incoming artwork over the live GL view without reading the desktop.
                    active.BringToFront();
                    switchCover = next.FadeIntoLoading();
                    if (switchCover != null) await Task.Delay(160, token);
                    token.ThrowIfCancellationRequested();
                }
                next.BringToFront();
                next.Update();
                if (switchCover != null) { switchCover.Dispose(); switchCover = null; }
                next.Focus();
                await next.LoadModelAsync(token);
                if (version != switchVersion || token.IsCancellationRequested || IsDisposed || Disposing || next.IsDisposed)
                    throw new OperationCanceledException(token);
                ActivateView(next, path, alternate, partner);
            }
            catch (Exception ex)
            {
                if (next != null && !next.IsDisposed) next.Dispose();
                // An older completion must never cover a newer loading view.
                if (version != switchVersion || IsDisposed || Disposing) return;
                if (switchCover != null) { switchCover.Dispose(); switchCover = null; }
                if (active != null && active.IsDisposed) active = null;
                if (active != null) { active.SetSwitchEnabled(true); active.BringToFront(); active.Focus(); }
                if (ex is OperationCanceledException || token.IsCancellationRequested) return;
                MessageBox.Show(this, ex.Message, "切换预览失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                if (active == null) Close();
            }
            finally
            {
                if (version == switchVersion && switchCancel != null)
                {
                    switchCancel.Dispose();
                    switchCancel = null;
                }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (switchCancel != null && keyData == Keys.Escape) { CancelSwitch(); Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) CancelSwitch();
            base.Dispose(disposing);
        }
    }

    internal enum OpeningMode { InitialOpen, ManualReplay, FormSwitch }

    internal sealed partial class LivePreviewForm : Form
    {
        internal OpeningMode Opening = OpeningMode.InitialOpen;
        internal string OpeningClip(OpeningMode mode)
        {
            return mode == OpeningMode.FormSwitch ?
                InteractionProfile.Find(model, "change_in", "login", "idle") :
                InteractionProfile.Find(model, "login", "change_in");
        }
        internal static void SizeForDesktop(Form form)
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            var frame = form.Size - form.ClientSize;
            form.MinimumSize = new Size(Math.Min(area.Width, PreviewTheme.Px(form, 680) + frame.Width),
                Math.Min(area.Height, PreviewTheme.Px(form, 515) + frame.Height));
            form.ClientSize = new Size(Math.Min(PreviewTheme.Px(form, 1090), area.Width - frame.Width),
                Math.Min(PreviewTheme.Px(form, 820), area.Height - frame.Height));
        }

        internal bool DeferShownLoad;
        private bool loadingModel, startupCompleted;
        private CancellationTokenSource loadCancel;
        private readonly ModelSurface surface = new ModelSurface();
        private readonly ComboBox clips = new ComboBox();
        private readonly Button pause = new PreviewButton("pause", "", true) { AccessibleName = "播放 / 暂停" };
        private readonly PreviewButton entryButton = new PreviewButton("entry", "入场", false) { Enabled = false };
        private readonly PreviewButton bgToggle = new PreviewButton("contrast", "", false) { AccessibleName = "切换画布底色" };
        private readonly Label previewTitle = new Label();
        private string fullTitle;
        private readonly TimeReadoutLabel status = new TimeReadoutLabel();
        private readonly Timer timer = new Timer { Interval = 16 };
        private readonly Stopwatch clock = new Stopwatch();
        private readonly string modelPath;
        internal Action ChangeForm;
        internal string PartnerName, AlternateName;
        internal int FormIndex, FormCount;
        private PreviewButton change;
        private string FormLabel { get { return FormIndex == 1 ? "形态一" : "形态二"; } }
        private string TargetLabel { get { return FormIndex == 1 ? "形态二" : "形态一"; } }
        internal void SetSwitchEnabled(bool enabled)
        {
            formButton.Enabled = enabled;
            if (change != null) change.Enabled = enabled;
        }
        private readonly PreviewButton formButton = new PreviewButton("switch", "切换形态", false) { AccentTint = true, Visible = false };
        private readonly VoicePlayer audio = new VoicePlayer();
        private VoiceLibrary voices;
        private InteractionProfile profile;
        private string activeCue, automaticCue, caption;
        private string captionCue;
        private float captionStart, captionEnd;
        private string currentIdle, nextIdle;
        private bool waitingForPose, actionPlaying;
        private bool inferredTransition;
        private string idleFallback;
        private TimedInteraction timedStage;
        private bool TargetedTimer { get { return timedStage != null && !string.IsNullOrEmpty(timedStage.Target); } }

        // Keep the playback clock, progress bar and deadline in real seconds.
        // Only the model samples the original, shorter motion timeline.
        private float motionRate = 1f;

        private double TargetDeadline()
        {
            float threshold = timedStage.Threshold;
            if (threshold <= 0 || threshold > 1) threshold = .9f;
            return duration * threshold;
        }

        private void UpdateTargetNotice()
        {
            if (!TargetedTimer) return;
            var target = surface.TimedTarget;
            string label = target == null ? timedStage.Target : target.Name;
            double remaining = Math.Max(0, TargetDeadline() - timeOffset - clock.Elapsed.TotalSeconds);
            string message = (timedStage.StepLabel ?? "限时点击") + "：请点击 " + label +
                " · 剩余 " + (Math.Ceiling(remaining * 10) / 10).ToString("0.0") + " 秒";
            // Countdown text changes often; keep tooltip updates out of this path.
            if (notice.Text != message) notice.Text = message;
            interactionNotice = message;
        }

        private bool ExpireTargetTimer()
        {
            if (!TargetedTimer || timeOffset + clock.Elapsed.TotalSeconds < TargetDeadline()) return false;
            bool conditional = timedStage.Branches != null;
            string follow = timedStage.Follow;
            string step = timedStage.StepLabel ?? "限时点击";
            timedStage = null;
            surface.CancelGesture();
            if (InteractionProfile.Find(model, follow).Length > 0) StartClip(follow, null, !CubismModel.IsIdle(follow));
            interactionNotice = conditional ? step + " 超时 · " + follow : step + " 超时 · 连击失败，动作结束后可重试";
            ShowNotice(interactionNotice);
            return true;
        }

        private bool HandleTargetTap(TouchZone zone)
        {
            if (!TargetedTimer) return false;
            if (ExpireTargetTimer()) return true;
            // The deadline wins ties. Only the current visible target can consume this step.
            if (zone == null || zone.Inactive || !zone.Center(model).HasValue ||
                !profile.Zones.Contains(zone) || !string.Equals(zone.Drawable, timedStage.Target, StringComparison.OrdinalIgnoreCase))
                return true;
            string action = timedStage.HitAction;
            if (timedStage.Branches != null)
            {
                var branch = timedStage.SelectBranch(model as CubismModel);
                if (branch == null) return true;
                action = branch.Action;
            }
            if (InteractionProfile.Find(model, action).Length == 0) return true;
            string result = timedStage.Branches == null ? timedStage.Result : "限时互动 · " + action;
            timedStage = null;
            surface.CancelGesture();
            StartClip(action, zone.Cue, !CubismModel.IsIdle(action));
            interactionEvents.Applied(zone);
            interactionNotice = string.IsNullOrEmpty(result) ? "命中目标，请等待下一步" : result;
            ShowNotice(interactionNotice);
            return true;
        }
        private float resumeAt;
        private string interactionNotice;
        private float lastFrame;
        private double controlTime;
        private bool programmatic, once, draggingModel, manualPreview;
        private InteractionSequence clickSequence = new InteractionSequence();
        private InteractionEvents interactionEvents = new InteractionEvents();
        private readonly Random random = new Random();
        private DateTime nextAuto;
        private bool interacted;
        private string ProfilePath { get { return modelPath + ".interaction.json"; } }
        private readonly bool spine;
        private PreviewModel model;
        private float duration;
        private bool dragging;
        private bool playing;
        private readonly Panel bar = new Panel(), bottom = new Panel(), captions = new Panel();
        private Action responsive;
        private bool loadingChromeHidden;
        private LoadingFadeCover loadingCover;
        private readonly LightSeekBar position = new LightSeekBar();

        private int Px(int dip) { return PreviewTheme.Px(this, dip); }

        public LivePreviewForm(string path) : this(path, null) { }

        internal LivePreviewForm(string path, Action switchView)
        {
            AppBrand.ApplyWindowIcon(this);
            spine = !path.EndsWith(".model3.json", StringComparison.OrdinalIgnoreCase);
            modelPath = Path.GetFullPath(path);
            if (spine)
            {
                string[] layers = SkinScanner.SpineLayers(modelPath);
                modelPath = SkinScanner.SpinePrimary(layers);
                string name = SkinScanner.SpineName(modelPath);
                Text = "动态立绘 Spine 窗口预览   ·   " +
                    (layers.Length > 1 ? name.Substring(0, name.Length - 1) : Path.GetFileName(path));
            }
            else Text = "Live2D 窗口预览   ·   " + Path.GetFileName(path).Replace(".model3.json", "");
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            Font = UiTheme.F(9F, FontStyle.Regular);
            BackColor = PreviewTheme.StageLight;
            LivePreviewForm.SizeForDesktop(this);
            KeyPreview = true;
            var layout = previewLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
            previewLayout.BackColor = PreviewTheme.StageLight;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(54)));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(32)));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(60)));
            foreach (Panel strip in new[] { bar, captions, bottom })
            {
                strip.Dock = DockStyle.Fill;
                strip.Margin = Padding.Empty;
                strip.BackColor = strip == captions ? PreviewTheme.CaptionBg : PreviewTheme.BarBg;
                strip.Resize += delegate { strip.Invalidate(); };
            }
            bar.Name = "bar";
            bottom.Name = "bottom";
            captions.Name = "captions";
            bar.Paint += (sender, e) => {
                using (var pen = new Pen(PreviewTheme.BorderSubtle))
                    e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
                using (var brush = new SolidBrush(PreviewTheme.AccentLight))
                    e.Graphics.FillRectangle(brush, 0, bar.Height - Px(2), Px(180), Px(2));
            };
            string badgeText = spine ? "动态立绘" : "Live2D";
            var badge = new Panel { Font = UiTheme.F(8.5F, FontStyle.Bold), AccessibleName = badgeText };
            badge.Paint += (sender, e) => TextRenderer.DrawText(e.Graphics, badgeText, badge.Font,
                badge.ClientRectangle, spine ? PreviewTheme.Teal : PreviewTheme.Accent, PreviewTheme.LabelFlags);
            previewTitle.TextAlign = ContentAlignment.MiddleLeft;
            previewTitle.UseCompatibleTextRendering = false;
            previewTitle.Font = UiTheme.F(10F, FontStyle.Bold);
            previewTitle.ForeColor = PreviewTheme.InkPrimary;
            previewTitle.AutoEllipsis = true;
            previewTitle.UseMnemonic = false;
            previewTitle.Text = fullTitle = EarlyLoadingTitle();
            var toggles = new Panel();
            toggles.Paint += (sender, e) => PreviewTheme.Box(e.Graphics, toggles.ClientRectangle,
                toggles.Height / 2, PreviewTheme.BarSub, PreviewTheme.BorderSubtle, 1);
            toggles.Controls.AddRange(new Control[] { interact, outlines, automatic, sound });
            tips.SetToolTip(interact, interact.AccessibleName);
            tips.SetToolTip(outlines, outlines.AccessibleName);
            tips.SetToolTip(automatic, automatic.AccessibleName);
            tips.SetToolTip(sound, "随动作播放角色语音，取消勾选可静音");
            tips.SetToolTip(options, "切换誓约语音、试听台词或编辑触点与动作");
            tips.SetToolTip(bgToggle, "切换深浅底色并清除背景");
            bgToggle.Click += delegate { ToggleBackdrop(); };
            var background = new PreviewButton("more", "", false) { AccessibleName = "更多预览选项" };
            var immerse = new PreviewButton("fullscreen", "沉浸全屏", true) {
                AccessibleName = "沉浸全屏 F11", Font = UiTheme.F(9F, FontStyle.Bold) };
            tips.SetToolTip(immerse, "F11 沉浸全屏 · H 切换港区界面 · Esc 返回");
            tips.SetToolTip(background, "背景、视线跟随、音量、音乐与壁纸导出");
            immerse.Click += delegate { SetImmersive(true); };
            background.Click += delegate { SceneMenu(background); };
            SetupQuality();
            formButton.Click += delegate {
                CloseMotionPicker();
                if (ChangeForm != null) ChangeForm();
            };
            var resetPose = new PreviewButton("restart", "重置姿态", false) { Visible = spine };
            resetPose.Click += delegate { ResetSpinePose(); };
            bar.Controls.Add(resetPose);
            bar.Controls.AddRange(new Control[] { badge, previewTitle, toggles, options, qualityButton,
                bgToggle, formButton, background, immerse });
            if (switchView != null)
            {
                change = new PreviewButton("switch", spine ? "Live2D" : "Spine", false);
                change.Click += delegate { CloseMotionPicker(); switchView(); };
                tips.SetToolTip(change, spine ? "切换到 Live2D" : "切换到 Spine");
                bar.Controls.Add(change);
            }

            clips.DropDownStyle = ComboBoxStyle.DropDownList;
            clips.AccessibleName = "预览动作";
            var picker = MotionPicker();
            var restart = new PreviewButton("restart", "", false) { AccessibleName = "从头重播" };
            tips.SetToolTip(pause, "播放 / 暂停 · Space");
            tips.SetToolTip(restart, "从头重播");
            entryButton.Click += delegate {
                if (model == null) return;
                string login = OpeningClip(OpeningMode.ManualReplay);
                if (login.Length > 0) ReplayGreeting(login);
            };
            position.AccessibleName = "动作播放进度";
            position.BackColor = PreviewTheme.BarBg;
            status.TextAlign = ContentAlignment.MiddleCenter;
            status.ForeColor = PreviewTheme.InkSecondary;
            status.Font = UiTheme.F(8.5F, FontStyle.Regular);
            status.Text = "载入中";
            var zoom = new Panel();
            var zoomOut = new PreviewButton("minus", "", false) { Segment = true };
            var reset = new PreviewButton("fit", "适应", false) { Segment = true };
            var zoomIn = new PreviewButton("plus", "", false) { Segment = true };
            zoom.Controls.AddRange(new Control[] { zoomOut, reset, zoomIn });
            zoom.Paint += (sender, e) => {
                PreviewTheme.Box(e.Graphics, zoom.ClientRectangle, Px(8), PreviewTheme.CardBg, PreviewTheme.BorderMid, 1);
                using (var line = new Pen(PreviewTheme.BorderSubtle))
                    foreach (int x in new[] { zoomOut.Right, reset.Right })
                        e.Graphics.DrawLine(line, x, Px(7), x, zoom.Height - Px(7));
            };
            SetupFrameRate();
            tips.SetToolTip(reset, "适应画布 · Home");
            tips.SetToolTip(zoomOut, "缩小 · 也可使用鼠标滚轮");
            tips.SetToolTip(zoomIn, "放大 · 也可使用鼠标滚轮");
            zoomOut.Click += delegate { surface.ZoomBy(1 / 1.2f); };
            zoomIn.Click += delegate { surface.ZoomBy(1.2f); };
            reset.Click += delegate { surface.ResetView(); };
            bottom.Controls.AddRange(new Control[] { picker, pause, restart, entryButton, position, status, rateButton, zoom });
            layout.Controls.Add(bar, 0, 0);
            layout.Controls.Add(new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 1);
            BuildInteractionPanel(layout);
            surface.Parent.BackColor = PreviewTheme.StageLight;
            captions.Paint += (sender, e) => {
                using (var line = new Pen(PreviewTheme.BorderSubtle))
                {
                    e.Graphics.DrawLine(line, 0, 0, captions.Width, 0);
                    e.Graphics.DrawLine(line, 0, captions.Height - 1, captions.Width, captions.Height - 1);
                }
            };
            var voice = new Panel { Font = UiTheme.F(8F, FontStyle.Bold) };
            voice.Paint += (sender, e) => {
                Color ink = oath.Checked ? PreviewTheme.Gold : PreviewTheme.Accent;
                PreviewTheme.Box(e.Graphics, voice.ClientRectangle, voice.Height / 2,
                    oath.Checked ? PreviewTheme.GoldBg : PreviewTheme.AccentSoft,
                    oath.Checked ? PreviewTheme.GoldBd : PreviewTheme.AccentBorder, 1);
                string label = oath.Checked ? "誓约" : "语音";
                int textW = TextRenderer.MeasureText(label, voice.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                int iconSize = Px(14), innerGap = Px(3);
                int totalW = iconSize + innerGap + textW, startX = (voice.Width - totalW) / 2;
                PreviewTheme.DrawNote(e.Graphics, new Rectangle(startX, (voice.Height - iconSize) / 2, iconSize, iconSize), ink);
                TextRenderer.DrawText(e.Graphics, label, voice.Font,
                    new Rectangle(startX + iconSize + innerGap, 0, textW + Px(2), voice.Height), ink,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            };
            notice.TextAlign = ContentAlignment.MiddleCenter;
            subtitle.TextAlign = ContentAlignment.MiddleLeft;
            subtitle.UseCompatibleTextRendering = false;
            notice.AutoEllipsis = subtitle.AutoEllipsis = true;
            notice.ForeColor = PreviewTheme.InkSecondary;
            subtitle.ForeColor = PreviewTheme.InkPrimary;
            subtitle.Font = UiTheme.F(9F, FontStyle.Regular);
            subtitle.UseMnemonic = notice.UseMnemonic = false;
            var shortcuts = new Label { ForeColor = PreviewTheme.InkSecondary,
                TextAlign = ContentAlignment.MiddleCenter, Font = UiTheme.F(8F, FontStyle.Regular) };
            captions.Controls.AddRange(new Control[] { voice, subtitle, notice, shortcuts });
            Action updateCaption = delegate {
                if (surface.HarborCaption != subtitle.Text)
                {
                    surface.HarborCaption = subtitle.Text;
                    if (immersed) surface.RefreshHarbor();
                }
                bool hasText = !string.IsNullOrEmpty(subtitle.Text);
                subtitle.Visible = voice.Visible = hasText;
                notice.Visible = !hasText && !string.IsNullOrEmpty(notice.Text);
                shortcuts.Visible = !hasText && string.IsNullOrEmpty(notice.Text);
                int width = Math.Max(1, captions.Width - Px(24));
                notice.SetBounds(Px(12), 1, width, Px(32) - 2);
                shortcuts.Bounds = notice.Bounds;
                string label = oath.Checked ? "誓约" : "语音";
                int textW = TextRenderer.MeasureText(label, voice.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                int iconSize = Px(14), innerGap = Px(3), padX = Px(8);
                int voiceW = iconSize + innerGap + textW + padX * 2, voiceH = Px(22);
                int prefix = voiceW + Px(10);
                int text = Math.Max(1, Math.Min(width - prefix,
                    subtitle.GetPreferredSize(Size.Empty).Width + Px(4)));
                int x = Math.Max(0, (captions.Width - text - prefix) / 2);
                voice.SetBounds(x, (captions.Height - voiceH) / 2, voiceW, voiceH);
                subtitle.SetBounds(x + prefix, 1, text, Math.Max(1, captions.Height - 2));
            };
            oath.CheckedChanged += delegate { updateCaption(); voice.Invalidate(); };
            subtitle.TextChanged += delegate { updateCaption(); };
            notice.TextChanged += delegate { updateCaption(); };
            captions.Resize += delegate { updateCaption(); };
            layout.Controls.Add(captions, 0, 3);
            layout.Controls.Add(bottom, 0, 4);
            Controls.Add(layout);

            Func<Control, int, int, int> buttonWidth = (button, minimum, extra) =>
                Math.Max(Px(minimum), TextRenderer.MeasureText(button.Text, button.Font, Size.Empty,
                    TextFormatFlags.NoPadding).Width + Px(extra));
            responsive = delegate {
                if (loadingChromeHidden || immersed || IsDisposed || Disposing) return;
                int w = ClientSize.Width;
                bool compact = w < Px(860), wide = w >= Px(1080);
                bool tight = !wide && w < Px(1000) && (change != null || ChangeForm != null);
                int pad = Px(compact ? 6 : 14), gap = Px(compact ? 2 : tight ? 4 : 7);
                int topHeight = Px(54), h = Px(32), y = (topHeight - h) / 2;
                int bottomHeight = Math.Max(Px(60), picker.PreferredSize.Height + Px(16));
                layout.RowStyles[1].Height = 0;
                layout.RowStyles[3].Height = Px(32);
                layout.RowStyles[4].Height = bottomHeight;
                int right = w - pad;
                Action<Control, int> placeRight = (c, width) => {
                    right -= width;
                    c.SetBounds(right, y, width, h);
                    right -= gap;
                };
                immerse.Text = compact ? "沉浸" : "沉浸全屏";
                placeRight(background, Px(34));
                if (spine)
                {
                    resetPose.IconOnly = compact || tight;
                    placeRight(resetPose, Px(resetPose.IconOnly ? 34 : 106));
                }
                if (ChangeForm != null)
                {
                    formButton.Text = (wide ? "切至" : "") + TargetLabel;
                    formButton.IconOnly = false;
                    formButton.Icon = "switch";
                    placeRight(formButton, buttonWidth(formButton, wide ? 92 : 62, 36));
                }
                if (change != null)
                {
                    change.Text = (wide ? "切至" : "") + TargetLabel;
                    placeRight(change, buttonWidth(change, compact ? 62 : 80, 36));
                }
                placeRight(bgToggle, Px(34));
                qualityButton.IconOnly = compact || (tight && change != null && ChangeForm != null);
                SizeQualityButton();
                placeRight(qualityButton, qualityButton.Width);
                options.Text = compact || tight ? "互动" : "语音与互动";
                placeRight(options, buttonWidth(options, compact || tight ? 72 : 134, compact || tight ? 44 : 54));
                placeRight(immerse, buttonWidth(immerse, compact ? 78 : 108, 40));
                int cell = Px(compact ? 48 : wide ? 64 : tight ? 52 : 56), inner = Px(compact ? 2 : 4);
                foreach (Control pill in toggles.Controls)
                {
                    using (var bold = new Font(pill.Font, FontStyle.Bold))
                    {
                        int textWidth = Math.Max(TextRenderer.MeasureText(pill.Text, pill.Font, Size.Empty, TextFormatFlags.NoPadding).Width,
                            TextRenderer.MeasureText(pill.Text, bold, Size.Empty, TextFormatFlags.NoPadding).Width);
                        cell = Math.Max(cell, textWidth + Px(7) + Px(5) + Px(16));
                    }
                }
                int tray = 4 * cell + 5 * inner;
                // Large fonts can consume the whole title area. Give the tray its own row if needed.
                int titleReserve = FormCount == 2 ? Px(68) : 0;
                bool wrap = right - tray - gap < pad + titleReserve;
                layout.RowStyles[0].Height = topHeight + (wrap ? Px(44) : 0);
                int tx = wrap ? (w - tray) / 2 : Math.Min(right - tray - gap, (w - tray) / 2);
                toggles.SetBounds(tx, wrap ? topHeight : Px(8), tray, Px(38));
                for (int i = 0; i < 4; i++)
                    toggles.Controls[i].SetBounds(inner + i * (cell + inner), Px(4), cell, Px(30));
                badge.SetBounds(pad, y, TextRenderer.MeasureText(badgeText, badge.Font, Size.Empty,
                    TextFormatFlags.NoPadding).Width + Px(2), h);
                int titleEnd = wrap ? right : tx - gap;
                bool showBadge = badge.Right + titleReserve <= titleEnd;
                badge.Visible = showBadge;
                int left = showBadge ? badge.Right + gap : pad;
                previewTitle.Visible = titleEnd > left + Px(12);
                previewTitle.SetBounds(left, y, Math.Max(1, titleEnd - left), h);
                FitPreviewTitle();
                shortcuts.Text = compact ? "Ctrl+F 动作 · 空格 播放/暂停 · 滚轮 缩放 · 左键 平移 · F11 全屏" :
                    "Ctrl+F 搜索动作   ·   空格 播放/暂停   ·   滚轮 缩放   ·   左键 平移   ·   F11 全屏";

                y = (bottomHeight - h) / 2;
                picker.Height = picker.PreferredSize.Height;
                picker.SetBounds(pad, (bottomHeight - picker.Height) / 2, Px(compact ? 132 : wide ? 226 : 174), picker.Height);
                pause.SetBounds(picker.Right + gap, y, Px(compact ? 32 : 40), h);
                restart.SetBounds(pause.Right + gap, y, Px(32), h);
                entryButton.SetBounds(restart.Right + gap, y, buttonWidth(entryButton, compact ? 38 : 50, 12), h);
                right = w - pad;
                int end = Px(compact ? 26 : 34);
                placeRight(zoom, Math.Max(Px(compact ? 92 : 122), end * 2 + 2 + buttonWidth(reset, 0, 12)));
                zoomOut.SetBounds(2, 2, end - 2, h - 4);
                reset.SetBounds(end + 1, 2, zoom.Width - 2 * end - 2, h - 4);
                zoomIn.SetBounds(zoom.Width - end, 2, end - 2, h - 4);
                zoom.Invalidate();
                int rateWidth = TextRenderer.MeasureText(rateButton.Text, rateButton.Font,
                    new Size(int.MaxValue, int.MaxValue), PreviewTheme.LabelFlags).Width;
                placeRight(rateButton, Math.Max(Px(compact ? 86 : 102), rateWidth + Px(40)));
                placeRight(status, Math.Max(Px(compact ? 88 : 104), status.RequiredWidth));
                int start = entryButton.Right + gap;
                position.SetBounds(start, Px(2), Math.Max(1, right - start), bottomHeight - Px(4));
                toggles.Invalidate();
                updateCaption();
            };
            Resize += delegate { responsive(); if (playing) UpdatePacing(); };
            qualityButton.TextChanged += delegate { responsive(); };
            rateButton.TextChanged += delegate { responsive(); };
            status.TextChanged += delegate { if (status.RequiredWidth > status.Width) responsive(); };
            PrepareLoading();
            clips.SelectedIndexChanged += delegate
            {
                if (programmatic) return;
                NoteUserInput();
                activeCue = automaticCue = null;
                if (spine)
                {
                    model.SpineEngine.CancelSequence();
                    string label = clips.Text;
                    if (model.SpineEngine.Blocked(label))
                    {
                        StartClip(currentIdle, null, false);
                        return;
                    }
                    StartClip(model.SpineEngine.MapExpression(label), null, !IsWaitingClip(label));
                    return;
                }
                ResetInteraction();
                once = !IsWaitingClip(clips.Text);
                if (!once) currentIdle = clips.Text;
                SelectMotion();
                // A numbered idle selected from the list has no parent page.
                // A catalog entry can describe other pages but not this one.
                // Give the pose one full loop to expose controls. Timed pages
                // keep their own continuation even when they have no buttons.
                if (model is CubismModel && clips.SelectedIndex > 0 && CubismModel.IsIdle(clips.Text) &&
                    !once && timedStage == null)
                    idleFallback = model.Clips[0].Label;
            };
            pause.Click += delegate { Toggle(); };
            restart.Click += delegate { NoteUserInput(); Seek(0); Play(true); };
            position.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                // Secondary buttons do not change the playback/seek state.
                if (e.Button != MouseButtons.Left) return;
                NoteUserInput();
                dragging = true;
                clock.Stop();
                UpdatePacing();
                SyncVoice(false, true);
            };
            position.MouseCaptureChanged += delegate { if (!position.Capture) FinishSeek(); };
            position.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) FinishSeek();
            };
            position.Scroll += delegate { NoteUserInput(); Seek(position.Value); };
            timer.Tick += delegate { Advance(); };
            surface.UserInput += NoteUserInput;
            surface.Tapped += Tap;
            surface.HoldReleased += ReleaseHold;
            surface.PointerDownZone = delegate(TouchZone zone) {
                var live = (CubismModel)model;
                live.Engine.DispatchingDown = true;
                try { ApplyZone(zone, false); }
                finally { live.Engine.DispatchingDown = false; }
            };
            Deactivate += delegate { if (surface.GestureActive) surface.CancelGesture(); };
            surface.DragCancelled += delegate(TouchZone zone) {
                var live = model as CubismModel;
                if (live != null)
                {
                    live.Engine.CancelDrag(zone);
                    live.CancelParameterDrag();
                }
                if (draggingModel) { draggingModel = false; Play(true); }
            };
            surface.Dragged += DragMotion;
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (MotionPickerOpen || clips.DroppedDown || editor.ContainsFocus) return;
                if (e.KeyCode == Keys.Space) Toggle();
                else if (e.KeyCode == Keys.Escape) (ParentForm ?? this).Close();
                else return;
                e.SuppressKeyPress = true;
            };
        }

        private void FitPreviewTitle()
        {
            string title = fullTitle;
            if (FormCount == 2 && title != null)
            {
                string suffix = " · " + FormLabel;
                string prefix = title.EndsWith(suffix, StringComparison.Ordinal) ? title.Substring(0,title.Length-suffix.Length) : title;
                while (prefix.Length > 0 && TextRenderer.MeasureText(title, previewTitle.Font).Width > previewTitle.Width)
                {
                    prefix = prefix.Substring(0, prefix.Length-1);
                    title = prefix.Length == 0 ? FormLabel : prefix.TrimEnd() + "…" + suffix;
                }
                previewTitle.Text = title;
                return;
            }
            if (TextRenderer.MeasureText(title, previewTitle.Font).Width > previewTitle.Width)
            {
                int separator = title.IndexOfAny(new[] { '·', '/' });
                if (separator > 0) title = title.Substring(0, separator).Trim();
            }
            previewTitle.Text = title;
        }

        private void UpdatePreviewTitle()
        {
            string id = spine ? SkinScanner.SpineName(modelPath) : Path.GetFileName(modelPath).Replace(".model3.json", "");
            string lookup = id.EndsWith("_hx", StringComparison.OrdinalIgnoreCase) ? id.Substring(0, id.Length - 3) : id;
            string title = SkinPairs.Title(lookup);
            bool approximate;
            var names = NameMapping.Load(AppPaths.NamesJsonPath);
            if (string.IsNullOrEmpty(title)) title = names.Lookup(lookup, out approximate);
            var live = model as CubismModel;
            var entry = live == null ? null : LiveCatalog.Get(live.Key);
            if (string.IsNullOrEmpty(title) && entry != null) title = entry.Title;
            if (string.IsNullOrEmpty(title)) title = id;
            fullTitle = NameMapping.CleanDisplayName(title);
            if (FormCount == 2)
            {
                fullTitle += " · " + FormLabel;
                Text = fullTitle;
                string hint = "当前：" + FormLabel + "（" + id + "）· 点击切换至" + TargetLabel + "（";
                if (change != null) tips.SetToolTip(change, hint + AlternateName + "）");
                if (ChangeForm != null) tips.SetToolTip(formButton, hint + PartnerName + "）");
            }
            surface.HarborShipName = fullTitle.Split(new[] { "  /  ", " · " }, StringSplitOptions.None)[0].Trim();
            FitPreviewTitle();
            tips.SetToolTip(previewTitle, title + "\n模型：" + id);
        }
        private double timeOffset;
        // A line can outlast its action and span several loops of the next idle.
        private double voiceOffset, continuedFrom;
        private double? touchVoiceStart;

        private void NoteUserInput()
        {
            interacted = true;
            nextAuto = DateTime.UtcNow.AddSeconds(26);
        }

        private bool BusyWithInput
        {
            get { return surface.GestureActive || surface.Editing || draggingModel || dragging ||
                MotionPickerOpen || rateMenu.Visible || qualityMenu.Visible || clips.DroppedDown || editor.Visible || (viewerMenu != null && viewerMenu.Visible); }
        }

        private void Play(bool running)
        {
            if (!running) surface.CancelPendingTap();
            playing = running && duration > 0;
            if (!playing)
            {
                surface.ResetMotionSampling();
                surface.Invalidate();
            }
            if (playing && !dragging) clock.Start();
            else clock.Stop();
            ((PreviewButton)pause).Icon = playing ? "pause" : "play";
            pause.Invalidate();
            if (topBar != null) topBar.Sync(playing, surface.ShowZones, surface.ShowHarbor);
            UpdatePacing();
            SyncVoice(playing && !dragging, false);
        }

        private void Toggle()
        {
            if (model == null) return;
            NoteUserInput();
            if (draggingModel) return;
            Play(!playing);
        }

        private void FinishSeek()
        {
            if (!dragging) return;
            dragging = false;
            if (Disposing || IsDisposed) return;
            NoteUserInput();
            if (playing)
            {
                SyncVoice(true, true);
                clock.Start();
                UpdatePacing();
            }
        }

        private void Seek(int value)
        {
            if (duration <= 0) return;
            if (touchVoiceStart.HasValue)
            {
                audio.Dispose();
                captionCue = activeCue = automaticCue = null;
                touchVoiceStart = null;
            }
            surface.ResetMotionSampling();
            if (!draggingModel && model is CubismModel) ((CubismModel)model).BeginBlend(0);
            clock.Reset();
            controlTime = 0;
            timeOffset = duration * value / position.Maximum;
            interactionEvents.Advance((float)Math.Max(0, timeOffset - lastFrame));
            if (duration > 0) interactionEvents.CheckClip(timeOffset / duration);
            SyncVoice(playing && !dragging, true);
            DrawTime((float)timeOffset);
            if (playing && !dragging) clock.Start();
        }

        private void DrawTime(float seconds)
        {
            lastFrame = seconds;
            if (duration > 0)
            {
                if (!dragging) position.Value = Math.Min(position.Maximum, (int)(seconds * position.Maximum / duration));
                status.Text = string.Format("{0:0.0} / {1:0.0}s", seconds, duration);
            }
            var live = model as CubismModel;
            if (live != null)
            {
                live.LipLevel = audio.Cue == null ? -1 : audio.Level;
                live.Gaze=surface.PointerGaze;
            }
            if (spine && spineFaceUntil != DateTime.MinValue && DateTime.UtcNow >= spineFaceUntil && !audio.Speaking)
            {
                model.OverlayExpression(null);
                spineFaceUntil = DateTime.MinValue;
            }
            model.Apply(seconds * motionRate);
            // A new idle can still contain the previous scene's touch meshes.
            // Only wait for the initial blend, not the smoothing on every loop.
            if (waitingForPose && !live.IsBlending) waitingForPose = false;
            surface.InTransition = actionPlaying || waitingForPose || (live != null && live.ControlsMoving);
            // Short timed windows must accept taps during their initial pose blend.
            if (TargetedTimer) surface.InTransition = false;
            UpdateTargetNotice();
            // A waiting page can show its controls late. Ignore meshes inherited
            // from the previous pose and use the same centers as hit testing.
            if (idleFallback != null && !surface.InTransition && seconds >= Math.Min(.25f, duration * .4f) &&
                profile.Zones.Any(zone => zone.Center(model).HasValue)) idleFallback = null;
            bool textOnly = audio.Cue == null && captionCue != null && (spine && DateTime.UtcNow < spineCaptionUntil ||
                seconds >= captionStart && seconds < captionEnd);
            string text = audio.Speaking || textOnly ? caption : "";
            if (subtitle.Text != text)
            {
                subtitle.Text = text;
                tips.SetToolTip(subtitle, text);
            }
            surface.Render();
        }

        private void PlanTransition(CubismModel live, string label)
        {
            bool idle = CubismModel.IsIdle(label);
            if (idle && !once) return;
            string destination = live.Engine.Destination(label) ?? profile.ConfiguredIdle(live, label);
            if (destination == null && !idle && label.StartsWith("touch_idle", StringComparison.OrdinalIgnoreCase))
            {
                // Let the background pose index build while the motion plays.
                // Configured destinations always take priority.
                inferredTransition = true;
                once = true;
                return;
            }
            if (destination != null && !(idle && destination == label))
            {
                nextIdle = destination;
                once = true;
            }
            else if (idle)
            {
                // Some buttons point straight to idleN without a touch_idleN
                // transition. Return to the calling page if no controls appear.
                if (label != model.Clips[0].Label && label != currentIdle)
                    idleFallback = currentIdle;
                currentIdle = label;
                nextIdle = null;
                once = false;
            }
        }

        private bool continuingHold;
        private void SelectMotion(double continuedVoiceTime = 0, float startAt = 0)
        {
            if (model == null) return;
            if (!continuingHold) surface.CancelPendingTap();
            if (interactionNotice != null && notice.Text == interactionNotice) ShowNotice("");
            interactionNotice = null;
            var states = profile == null ? null : profile.States;
            timedStage = null;
            surface.TimedTarget = null;
            inferredTransition = false;
            idleFallback = null;
            voiceOffset = continuedVoiceTime;
            touchVoiceStart = null;
            if (voiceOffset == 0)
            {
                audio.Dispose();
                captionCue = null;
            }
            manualPreview = false;
            clock.Reset();
            playing = false;
            surface.ResetMotionSampling();
            UpdatePacing();
            duration = 0;
            var clip = clips.SelectedItem as PreviewModel.Clip;
            var live = model as CubismModel;
            try
            {
                if (live != null)
                {
                    live.IdleLabel = currentIdle;
                    if (clip != null) live.ResetForAction(clip.Label, profile == null ? null : profile.States);
                }
                if (spine && once && clip != null) model.SpineEngine.BeginAction(clip.Label);
                duration = model.SelectClip(clip);
                if (live != null && clip != null) live.Engine.Enter(clip.Label);
                if (live != null && profile != null && clip != null && duration > 0)
                {
                    clickSequence.Ensure(live, profile);
                    clickSequence.Played(clip.Label);
                    interactionEvents.Ensure(live, profile);
                    interactionEvents.BeginClip(clip.Label, currentIdle);
                    // Waiting-loop changes are not action-play notifications.
                    if (!CubismModel.IsIdle(clip.Label)) interactionEvents.Played(clip.Label);
                }
                if (live != null && profile != null && clip != null) PlanTransition(live, clip.Label);
                actionPlaying = once || !IsWaitingClip(clip == null ? "" : clip.Label);
                motionRate = 1f;
                if (!actionPlaying && states != null && clip != null)
                {
                    if (states.Timed != null) states.Timed.TryGetValue(clip.Label, out timedStage);
                    if (TargetedTimer)
                    {
                        surface.TimedTarget = profile.Zones.FirstOrDefault(z => string.Equals(z.Drawable, timedStage.Target, StringComparison.OrdinalIgnoreCase));
                        if (surface.TimedTarget == null || surface.TimedTarget.ManualClick ||
                            surface.TimedTarget.ManualDrag || surface.TimedTarget.Inactive)
                        {
                            timedStage = null;
                            surface.TimedTarget = null;
                        }
                        else
                        {
                            // Stretch short tap windows before the original cutoff.
                            // Extending the timeout alone would let the target loop away.
                            double deadline = TargetDeadline();
                            if (deadline > 0 && deadline < 1.0)
                                motionRate = (float)(deadline / (deadline + .25));
                        }
                    }
                    string hint;
                    if (states.Hints != null && states.Hints.TryGetValue(clip.Label, out hint))
                    {
                        interactionNotice = hint;
                        ShowNotice(hint);
                    }
                }
                if (live != null && profile != null)
                {
                    live.CrossFade(startAt * motionRate);
                }
                duration /= motionRate;
                waitingForPose = !actionPlaying && live != null && live.IsBlending;
                surface.InTransition = actionPlaying || waitingForPose;
            }
            catch (Exception ex)
            {
                if (clip != null && clips.SelectedIndex != 0 && model.Clips.Count > 0)
                {
                    string fallback = currentIdle;
                    if (string.IsNullOrEmpty(fallback) || fallback == clip.Label) fallback = model.Clips[0].Label;
                    StartClip(fallback, null, false);
                    ShowNotice("无法播放 " + clip.Label + "，请重新提取此皮肤。 " + ex.Message);
                    return;
                }
                throw new InvalidDataException("无法加载待机动作，请重新提取此皮肤。 " + ex.Message, ex);
            }
            position.TotalSeconds = duration;
            pause.Enabled = position.Enabled = duration > 0;
            controlTime = 0;
            timeOffset = Math.Min(startAt, duration);
            if (duration <= 0) status.Text = "静态姿势";
            nextAuto = DateTime.UtcNow.AddSeconds(26);
            StartEffect(clip==null ? null : clip.Label);
            if (voiceOffset == 0) PrepareVoice(activeCue, false);
            continuedFrom=voiceOffset==0 ? 0 : timeOffset;
            DrawTime((float)timeOffset);
            Play(true);
            surface.Focus();
        }

        private void ReleaseHold(TouchZone zone)
        {
            if (profile == null || profile.DisableTouch || !profile.Zones.Contains(zone)) return;
            var rule = interactionEvents.Hold(zone);
            if (rule == null || string.IsNullOrEmpty(rule.ReleaseAction)) return;
            var charge = interactionEvents.Charge(zone);
            if (charge != null)
            {
                ((CubismModel)model).ChargeParameter(charge, (float)surface.HoldClock.Elapsed.TotalSeconds, true);
                // Releasing the hold ends its motion without discarding the aiming page.
                if (rule.ReleaseAction == "idle") { StartClip(currentIdle, null, false); return; }
            }
            StartClip(rule.ReleaseAction, null, !CubismModel.IsIdle(rule.ReleaseAction));
        }

        private bool AdvanceHold(double held)
        {
            var zone = surface.HeldZone;
            if (zone == null || once || timedStage != null || surface.InTransition ||
                profile == null || profile.DisableTouch || !profile.Zones.Contains(zone)) return false;
            var rule = interactionEvents.Hold(zone);
            int index = surface.HoldStep;
            if (rule == null || index >= rule.HoldActions.Length ||
                !(rule.HoldSeconds[index] > 0 && held >= rule.HoldSeconds[index])) return false;
            string action = InteractionProfile.Find(model, rule.HoldActions[index]);
            if (string.IsNullOrEmpty(action) || (index == 0 && !zone.Center(model).HasValue)) return false;
            surface.HoldStep++;
            if (interactionEvents.Charge(zone) == null) surface.HoldClock.Restart();
            continuingHold = true;
            try { StartClip(action, zone.Cue, true); }
            finally { continuingHold = false; }
            interactionNotice = zone.Name + " · 长按 " + (index + 1) + "/" + rule.HoldActions.Length +
                (index + 1 < rule.HoldActions.Length ? " · 继续按住进入下一段" : "");
            ShowNotice(interactionNotice);
            return true;
        }

        private void Advance()
        {
            if (duration <= 0 || dragging || !playing) return;
            if (surface.HeldZone != null)
            {
                double held = surface.HoldClock.Elapsed.TotalSeconds;
                if (AdvanceHold(held)) return;
                if (surface.HoldStep > 0)
                {
                    var charge = interactionEvents.Charge(surface.HeldZone);
                    if (charge != null) ((CubismModel)model).ChargeParameter(charge, (float)held, false);
                }
            }
            double elapsed = clock.Elapsed.TotalSeconds;
            var live = model as CubismModel;
            interactionEvents.Advance((float)Math.Max(0, elapsed - controlTime));
            if (live != null)
            {
                float dt = (float)Math.Max(0, elapsed - controlTime);
                live.AdvanceEffect(dt);
                live.AdvanceControls(dt);
                string queued = live.Engine.TakeAction();
                if (queued != null && InteractionProfile.Find(live, queued).Length > 0)
                {
                    surface.CancelGesture();
                    StartClip(queued, null, !CubismModel.IsIdle(queued));
                    return;
                }
            }
            controlTime = elapsed;
            double time = timeOffset + elapsed;
            interactionEvents.CheckClip(time / duration);
            if (ExpireTargetTimer()) return;
            if (timedStage != null && timedStage.Automatic && time >= TargetDeadline())
            {
                if (timedStage.Branches == null)
                {
                    var step = timedStage;
                    timedStage = null;
                    surface.CancelGesture();
                    StartClip(step.Follow, null, !CubismModel.IsIdle(step.Follow));
                    if (once && clips.Text == step.Follow && !string.IsNullOrEmpty(step.NextIdle))
                    {
                        inferredTransition = false;
                        nextIdle = step.NextIdle;
                    }
                    return;
                }
                // Sample the settled frame even when playback skipped over the threshold.
                DrawTime((float)Math.Min(time, duration));
                var branch = timedStage.SelectBranch(live);
                if (branch != null)
                {
                    timedStage = null;
                    StartClip(branch.Action, null, true);
                    if (once && string.Equals(clips.Text, branch.Action, StringComparison.OrdinalIgnoreCase))
                    {
                        inferredTransition = false;
                        nextIdle = branch.NextIdle;
                    }
                    return;
                }
            }
            if (timedStage != null && !timedStage.Automatic && !TargetedTimer && time >= duration &&
                InteractionProfile.Find(model, timedStage.Follow).Length > 0)
            {
                StartClip(timedStage.Follow, null, true);
                return;
            }
            // A slow frame or a seek may have skipped the whole settled pose.
            if (idleFallback != null && time >= duration) DrawTime(duration);
            if ((once || idleFallback != null) && time >= duration)
            {
                if (spine)
                {
                    string segment = model.SpineEngine.NextAction();
                    if (segment != null)
                    {
                        StartClip(segment, null, true);
                        nextIdle = model.SpineEngine.HomeIdle;
                        return;
                    }
                }
                string destination = idleFallback ?? nextIdle ?? currentIdle;
                if (inferredTransition && live != null)
                    destination = live.InferNextIdle(live.SelectedLabel) ?? destination;
                bool checkControls = inferredTransition && destination != model.Clips[0].Label;
                if (destination != currentIdle && live != null) live.FinishTransition();
                // Finish the animation at its own boundary. Keep the open audio
                // buffer running across the automatic transition only.
                double speechTime = voiceOffset + time;
                bool continueVoice = audio.Cue != null && speechTime < audio.EndTime;
                float startAt = destination == currentIdle ? resumeAt : 0;
                continuingHold = surface.HoldStep > 0;
                if (live != null) live.SampleAtEnd();
                try { SwitchClip(destination, null, false, continueVoice ? speechTime : 0, startAt); }
                finally { continuingHold = false; }
                if (spine && destination != model.Clips[0].Label)
                    ShowNotice(destination == "ex" ? "EX 待机 · 点击或滑动可返回常态" : "再次点击同一触点继续");
                else if (spine) ShowNotice("");
                if (checkControls && currentIdle == destination) idleFallback = model.Clips[0].Label;
                return;
            }
            if (profile != null && profile.AutoPlay && !once && (clips.SelectedIndex == 0 ||
                (spine && currentIdle != model.SpineEngine.HomeIdle)) &&
                DateTime.UtcNow >= nextAuto && !BusyWithInput && !surface.InTransition &&
                (audio.Cue == null || (!touchVoiceStart.HasValue && voiceOffset == 0 && !manualPreview)))
            {
                nextAuto = DateTime.UtcNow.AddSeconds(26);
                if (spine && currentIdle != model.SpineEngine.HomeIdle)
                {
                    SpineVoice("main_" + random.Next(1, 4), "自动互动");
                    return;
                }
                var candidates = model.Clips.Where(c => c.Label.StartsWith("main_") && interactionEvents.Allows(c.Label)).ToArray();
                if (candidates.Length == 0)
                    candidates = model.Clips.Where(c => c.Label.StartsWith("touch_idle") ||
                        c.Label.StartsWith("ex") || c.Label.StartsWith("待机") || c.Label.StartsWith("闲置")).Where(c => interactionEvents.Allows(c.Label)).ToArray();
                if (spine) candidates = candidates.Where(c => !model.SpineEngine.IsKnownIdle(c.Label) &&
                    !model.SpineEngine.Blocked(c.Label)).ToArray();
                if (candidates.Length > 0)
                {
                    StartClip(candidates[random.Next(candidates.Length)].Label, null, true);
                    return;
                }
            }
            SyncVoice(true, false);
            if (WindowState == FormWindowState.Minimized) return;
            float frame = (float)(time % duration);
            DrawTime(frame);
        }

        private void StopVoice()
        {
            audio.Dispose();
            if (touchVoiceStart.HasValue || manualPreview || voiceOffset > 0) activeCue = automaticCue = null;
            touchVoiceStart = null;
            voiceOffset = 0;
            manualPreview = false;
            captionCue = null;
            subtitle.Text = "";
            tips.SetToolTip(subtitle, "");
        }

        private void SetVoiceVolume(int level)
        {
            audio.Volume=effect.Volume=level;
            SyncVoice(playing && !dragging,false);
        }

        private void SyncVoice(bool run, bool seek)
        {
            if(effect.Cue!=null)
            {
                try { effect.Sync(timeOffset+clock.Elapsed.TotalSeconds,run && !profile.Muted && audio.Cue==null,seek); }
                catch(Exception) { effect.Dispose(); }
            }
            if (audio.Cue == null || duration <= 0) return;
            double time = timeOffset + clock.Elapsed.TotalSeconds;
            if (voiceOffset > 0 || touchVoiceStart.HasValue || manualPreview)
            {
                time += voiceOffset - (voiceOffset>0 ? continuedFrom : touchVoiceStart.GetValueOrDefault());
                if (time >= audio.EndTime)
                {
                    StopVoice();
                    return;
                }
            }
            else if (!once && !manualPreview) time %= duration;
            try { audio.Sync(time, run, seek); }
            catch (Exception ex) { StopVoice(); ShowNotice(ex.Message); }
        }

        // An early tap may precede the asynchronous voice catalog. Retain the
        // action hint so a later lookup still prefers the current skin. Only
        // an explicit binding is an exact file name, including unsuffixed ones.
        private string PreferredCue(string cue)
        {
            if (!string.IsNullOrEmpty(cue) || string.IsNullOrEmpty(automaticCue)) return cue;
            return voices != null ? voices.Match(automaticCue, null) :
                VoiceLibrary.CueName(automaticCue) + VoiceSource.Suffix(modelPath);
        }

        private void PrepareVoice(string cue, bool audition)
        {
            if (profile == null || (!audition && profile.Muted)) return;
            string action = clips.Text;
            if (!audition) cue = PreferredCue(cue);
            string match = voices == null ? null : voices.Match(action, cue);
            captionCue = match ?? cue;
            if (string.IsNullOrEmpty(captionCue))
            {
                if (IsWaitingClip(action)) return;
                captionCue = VoiceLibrary.CueName(action) + VoiceSource.Suffix(modelPath);
            }
            caption = VoiceSource.Subtitle(modelPath, captionCue) ?? "";
            if (spine) ApplySpineFace(captionCue);
            int offset = audition ? 0 : profile.Delay + VoiceSource.DelayMs(modelPath, action);
            var cubism = model as CubismModel;
            if (!audition && cubism != null && offset == profile.Delay)
                offset += cubism.SpeechStartMs;
            captionStart = Math.Max(0, offset / 1000f);
            captionEnd = Math.Min(duration, captionStart + Math.Max(3, caption.Length / 4f));
            if (match == null) return;
            if (library.Items.Contains(match)) library.SelectedItem = match;
            try
            {
                audio.Open(match, voices.Files[match], offset);
                voiceOffset = 0;
            }
            catch (Exception ex) { audio.Dispose(); ShowNotice(ex.Message); }
        }

        private void ResetInteraction()
        {
            nextIdle = null;
            resumeAt = 0;
            currentIdle = model.Clips.Count > 0 ? model.Clips[0].Label : "";
            var live = model as CubismModel;
            if (model.SpineEngine != null) model.SpineEngine.Reset();
            if (profile != null) profile.ResetChoices();
            if (live != null) { live.ClearSwitches(); live.Engine.Reset(); }
            clickSequence.Ensure(live, profile, true);
            interactionEvents.Ensure(live, profile, true);
        }

        private void StartClip(string name, string cue, bool single)
        {
            SwitchClip(name, cue, single, 0);
        }

        private void SwitchClip(string name, string cue, bool single, double continuedVoiceTime, float startAt = 0,
            string preferred = null)
        {
            int index = model.Clips.FindIndex(c => string.Equals(c.Label, name, StringComparison.OrdinalIgnoreCase));
            if (index < 0 && !string.IsNullOrEmpty(name))
            {
                ShowNotice("缺少动作 " + name + "，请在交互面板重新绑定或重新提取皮肤。");
                return;
            }
            if (index < 0 && model.Clips.Count > 0)
            {
                index = Math.Max(0, model.Clips.FindIndex(c => c.Label == currentIdle));
                name = model.Clips[index].Label;
            }
            float pressedAt = lastFrame;
            float earliest = 0;
            bool resume = single && timedStage != null && timedStage.ResumeAfter != null &&
                timedStage.ResumeAfter.TryGetValue(name, out earliest);
            resumeAt = 0;
            if (!single && (!spine || model.SpineEngine.IsKnownIdle(name)))
            {
                currentIdle = name;
                if (spine) model.SpineEngine.EnterIdle(name);
            }
            nextIdle = single ? currentIdle : null;
            once = single;
            activeCue = cue;
            automaticCue = preferred;
            programmatic = true;
            try { clips.SelectedIndex = index; }
            finally { programmatic = false; }
            SelectMotion(continuedVoiceTime, startAt);
            // Keep the timed stage advancing during a reaction to a moving target.
            if (resume && clips.Text == name) resumeAt = Math.Max(earliest, pressedAt + duration);
        }

        [System.Runtime.InteropServices.DllImport("winmm.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int mciSendString(string command,System.Text.StringBuilder result,int length,IntPtr window);
        private string track,trackName;
        private void CloseTrack()
        {
            if(track==null) return;
            mciSendString("close "+track,null,0,IntPtr.Zero);
            track=trackName=null;
        }
        internal static string FindTrack(string folder,string key,string cfg)
        {
            string music=SkinTags.Scene(cfg,key).Music;
            foreach(string name in new[]{music,string.IsNullOrEmpty(music)?null:"bgm-"+music,key})
            {
                if(string.IsNullOrEmpty(name) || !System.Text.RegularExpressions.Regex.IsMatch(name,@"^[A-Za-z0-9_-]+$")) continue;
                foreach(string ext in new[]{".mp3",".wav"})
                {
                    string path=Path.Combine(folder,name+ext);
                    if(File.Exists(path)) return path;
                }
            }
            return null;
        }
        private bool PlayTrack(string file)
        {
            if(string.IsNullOrEmpty(file) || file.IndexOf('"')>=0 || file.StartsWith(@"\\") || !File.Exists(file))
            { ShowNotice("请选择本机可读的音频文件。"); return false; }
            string alias="bg"+Guid.NewGuid().ToString("N");
            string type=Path.GetExtension(file).Equals(".wav",StringComparison.OrdinalIgnoreCase)?"waveaudio":"mpegvideo";
            if(mciSendString("open \""+file+"\" type "+type+" alias "+alias,null,0,IntPtr.Zero)!=0)
            { ShowNotice("无法打开所选音轨，请检查本地音频格式。"); return false; }
            if(mciSendString("play "+alias+" repeat",null,0,IntPtr.Zero)!=0 &&
               mciSendString("play "+alias,null,0,IntPtr.Zero)!=0)
            {
                mciSendString("close "+alias,null,0,IntPtr.Zero);
                ShowNotice("当前设备无法播放此音轨。");
                return false;
            }
            CloseTrack();
            track=alias;
            trackName=Path.GetFileName(file);
            ShowNotice("正在播放 "+trackName);
            return true;
        }
        private void OpenTrack()
        {
            using(var dialog=new OpenFileDialog {Filter="本地背景音乐|*.mp3;*.wav",CheckFileExists=true})
                if(dialog.ShowDialog(this)==DialogResult.OK) PlayTrack(dialog.FileName);
        }

        private int backgroundVersion;
        internal sealed class BackgroundChoice : IDisposable
        {
            internal Image Still;
            internal string Video, Id;
            public void Dispose() { if(Still!=null) Still.Dispose(); Still=null; }
        }

        private static void CacheBackground(string folder, string id, Image image)
        {
            string path = Path.Combine(folder, "star_level_bg_" + id + ".png");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(folder);
                try
                {
                    image.Save(temp, System.Drawing.Imaging.ImageFormat.Png);
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                }
                finally { File.Delete(temp); }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Runtime.InteropServices.ExternalException) { }
        }

        // Match the exact game id. Keep the static poster while starting or recovering video.
        internal static BackgroundChoice FindBackground(string key,string cfg,SkinSource source,string folder)
        {
            string[] ids=SkinTags.Load(cfg).Backgrounds(key).Where(id => id != "0" &&
                System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{1,32}\z")).Distinct().ToArray();
            if(ids.Length==0) throw new InvalidDataException("未找到背景编号。请在主界面筛选菜单选择游戏数据表目录。");
            var roots=new System.Collections.Generic.List<string>();
            string cache=Environment.GetEnvironmentVariable("AZURLANE_BG_CACHE");
            if(string.IsNullOrWhiteSpace(cache)) cache=Path.Combine(AppPaths.BaseDir,"CardCache","bg");
            if(Directory.Exists(folder)) roots.Add(folder);
            roots.Add(cache);
            if(source!=null && !source.Remote) roots.Add(source.Root);
            using(var reader=source==null ? null : new SkinPortraitReader(source))
            {
                for(int pass=0;pass<(reader==null ? 1 : 2);pass++)
                foreach(string id in ids)
                {
                    bool cached=false;
                    var result=new BackgroundChoice { Id=id };
                    try
                    {
                        if(pass==0) foreach(string root in roots)
                        {
                            foreach(string name in new[]{"bg-"+id,"star_level_bg_"+id,@"ui\star_level_bg_"+id,@"bg\star_level_bg_"+id})
                            {
                                string path=Path.Combine(root,name);
                                if(result.Video==null) result.Video=new[]{path+".mp4",path+".usm"}.FirstOrDefault(File.Exists);
                                if(result.Still!=null) continue;
                                foreach(string ext in new[]{".png",".jpg",".jpeg"})
                                {
                                    if(!File.Exists(path+ext)) continue;
                                    try
                                    {
                                        using(var image=Image.FromFile(path+ext))
                                            if((long)image.Width*image.Height<=32000000 && image.Width<=8192 && image.Height<=8192)
                                            {
                                                result.Still=new Bitmap(image);
                                                cached=root==cache;
                                            }
                                    }
                                    catch(ArgumentException) { }
                                    catch(OutOfMemoryException) { }
                                    catch(IOException) { }
                                    if(result.Still!=null) break;
                                }
                            }
                        }
                        if(pass==1)
                        {
                            var line=reader.Read("bg:"+id);
                            if(!string.IsNullOrEmpty(line) && line[0]=='=')
                                using(var buffer=new MemoryStream(Convert.FromBase64String(line.Substring(1))))
                                using(var image=Image.FromStream(buffer)) result.Still=new Bitmap(image);
                        }
                        if(result.Still!=null && !cached) CacheBackground(cache,id,result.Still);
                        if(result.Still!=null || result.Video!=null) return result;
                    }
                    catch { result.Dispose(); throw; }
                }
            }
            throw new InvalidDataException("未找到背景 "+string.Join(" / ",ids)+"，已保留当前画面。");
        }

        internal static Image GameBackground(string key,string cfg,SkinSource source)
        {
            return FindBackground(key,cfg,source,null).Still;
        }

        private string backgroundFolder;
        private string SkinKey
        {
            get
            {
                if(!spine) return Path.GetFileName(modelPath).Replace(".model3.json","");
                var key=SkinScanner.SpineName(modelPath);
                return SkinScanner.SpineLayers(modelPath).Length>1 ? key.Substring(0,key.Length-1) : key;
            }
        }
        private bool SelectDecoder()
        {
            if(File.Exists(videoDecoder)) return true;
            using(var dialog=new OpenFileDialog {Title="播放动态背景需选择本地 FFmpeg，取消保留静态画面",Filter="FFmpeg|ffmpeg.exe",FileName="ffmpeg.exe"})
            {
                if(dialog.ShowDialog(this)!=DialogResult.OK) return false;
                videoDecoder=dialog.FileName;
                return true;
            }
        }

        internal static BackgroundChoice ReadBackground(string key, AppConfig config, string folder)
        {
            string input=config.LastInput ?? "";
            var source=!string.IsNullOrWhiteSpace(input) && Directory.Exists(input)
                ? new SkinSource {Root=input} : null;
            try { return FindBackground(key,config.GalleryData,source,folder); }
            catch(InvalidDataException)
            {
                var remote=AndroidBridge.Find(System.Threading.CancellationToken.None,new System.Collections.Generic.List<string>()).FirstOrDefault();
                if(remote==null) throw;
                return FindBackground(key,config.GalleryData,remote,folder);
            }
        }

        private async void OriginalBackground()
        {
            int version=++backgroundVersion;
            string key=SkinKey, folder=backgroundFolder;
            var config=AppConfig.Load();
            ShowNotice("正在读取原版背景…");
            try
            {
                using(var choice=await System.Threading.Tasks.Task.Run(delegate {
                    return ReadBackground(key,config,folder);
                }))
                {
                    if(version!=backgroundVersion || IsDisposed) return;
                    if(choice.Still!=null)
                    {
                        surface.SetBackdrop(choice.Still);
                        choice.Still=null;
                        ShowNotice("原版静态背景 · "+choice.Id);
                    }
                    if(choice.Video==null || !SelectDecoder() || IsDisposed || version!=backgroundVersion) return;
                    surface.VideoError=delegate { ShowNotice("视频无法解码，已恢复静态画面。"); };
                    surface.SetVideo(videoDecoder,choice.Video);
                    ShowNotice("原版动态背景 · "+choice.Id);
                }
            }
            catch(Exception ex) { if(version==backgroundVersion && !IsDisposed) ShowNotice(ex.Message); }
        }

        private string videoDecoder;
        private void ChooseVideo()
        {
            using(var dialog=new OpenFileDialog {Title="选择本地动态背景",Filter="视频背景|*.mp4;*.usm"})
            {
                if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                string path=dialog.FileName;
                if(!SelectDecoder()) return;
                try
                {
                    backgroundVersion++;
                    surface.VideoError=delegate { ShowNotice("动态背景读取中断，请检查视频和 FFmpeg 格式支持。"); };
                    surface.SetVideo(videoDecoder,path);
                    ShowNotice("动态背景 · "+Path.GetFileName(path));
                }
                catch(Exception ex) { ShowNotice(ex.Message); }
            }
        }

        private void ExportWallpaper()
        {
            if(duration<=0 || clips.SelectedIndex<0) return;
            string file;
            using(var save=new SaveFileDialog {Title="当前动作 · 按窗口中心裁为 16:9 · 纯色背景 · 无声",Filter="4K 60 FPS|*.mp4",FileName=clips.Text+".mp4"})
            {
                if(save.ShowDialog(this)!=DialogResult.OK) return;
                file=save.FileName;
            }
            if(!File.Exists(videoDecoder))
            {
                using(var dlg=new OpenFileDialog {Title="选择本地 FFmpeg",Filter="FFmpeg|ffmpeg.exe",FileName="ffmpeg.exe"})
                {
                    if(dlg.ShowDialog(this)!=DialogResult.OK) return;
                    videoDecoder=dlg.FileName;
                }
            }
            string label=clips.Text;
            int frames=Math.Max(1,(int)Math.Ceiling(duration*60));
            bool resume=playing;
            Play(false);
            using(var stop=new System.Threading.CancellationTokenSource())
            using(var dialog=new Form { Text="导出 4K 壁纸",StartPosition=FormStartPosition.CenterParent,
                ClientSize=new Size(380,90),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false })
            {
                var bar=new ProgressBar {Dock=DockStyle.Top,Maximum=frames};
                var cancel=new Button {Text="取消",Location=new Point(145,40),Size=new Size(90,32)};
                cancel.Click+=delegate { stop.Cancel(); cancel.Enabled=false; };
                dialog.Controls.AddRange(new Control[]{bar,cancel});
                bool done=false;
                string message="已导出 "+file;
                dialog.FormClosing+=delegate(object sender,FormClosingEventArgs e){if(!done){stop.Cancel();e.Cancel=true;}};
                dialog.Shown+=async delegate {
                    try
                    {
                        await System.Threading.Tasks.Task.Run(()=>surface.WriteWallpaper(modelPath,label,videoDecoder,file,frames,stop.Token,
                            n=>{ if(n%6==0) dialog.BeginInvoke((Action)delegate {bar.Value=n;}); }));
                    }
                    catch(OperationCanceledException) { message="已取消导出"; }
                    catch(Exception ex) { message="导出失败 "+ex.Message; }
                    finally {done=true;dialog.Close();}
                };
                dialog.ShowDialog(this);
                ShowNotice(message);
            }
            if(resume) Play(true);
        }

        private void ToggleBackdrop()
        {
            backgroundVersion++;
            surface.SetBackdrop(null);
            surface.BackColor = surface.BackColor.R < 128 ? PreviewTheme.StageLight : PreviewTheme.StageDark;
            surface.Invalidate();
        }

        private void SceneMenu(Control button)
        {
            if (model == null) return;
            var menu = new ContextMenuStrip { Renderer = new LightMenuRenderer() };
            PreviewTheme.SmoothFadeMenu(menu);
            menu.Closed+=delegate { if(IsHandleCreated) BeginInvoke((Action)delegate {menu.Dispose();}); };
            menu.Items.Add("重播入场",null,delegate {
                string login=OpeningClip(OpeningMode.ManualReplay);
                if(login.Length>0) ReplayGreeting(login);
                else ShowNotice("当前模型没有入场动作。");
            }).Enabled=OpeningClip(OpeningMode.ManualReplay).Length>0;

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("加载原版背景",null,delegate { OriginalBackground(); });
            menu.Items.Add("按编号匹配本地背景目录…",null,delegate {
                using(var dlg=new FolderBrowserDialog {Description="选择含 bg-编号 或 star_level_bg_编号 文件的目录",ShowNewFolderButton=false})
                    if(dlg.ShowDialog(this)==DialogResult.OK) { backgroundFolder=dlg.SelectedPath; OriginalBackground(); }
            });
            menu.Items.Add("本地动态背景 MP4 / USM…",null,delegate { ChooseVideo(); });
            menu.Items.Add("本地图片或动态图…",null,delegate {
                using(var dialog=new OpenFileDialog {Filter="图片|*.png;*.jpg;*.jpeg;*.gif"})
                {
                    if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                    backgroundVersion++;
                    Image image=null;
                    try { image=Image.FromFile(dialog.FileName); surface.SetBackdrop(image); image=null; }
                    catch(Exception ex) { ShowNotice("无法载入背景 "+ex.Message); }
                    finally { if(image!=null) image.Dispose(); }
                }
            });
            menu.Items.Add("切换深浅底色并清除背景", null, delegate { ToggleBackdrop(); });
            menu.Items.Add(new ToolStripSeparator());
            var cubism=model as CubismModel;
            var look=new ToolStripMenuItem("视线跟随") { Checked=surface.FollowPointer,
                Enabled=cubism!=null && (cubism.HasParameter("ParamEyeBallX") || cubism.HasParameter("ParamEyeBallY")) };
            look.Click+=delegate { surface.FollowPointer=!surface.FollowPointer; };
            menu.Items.Add(look);

            var volume=new ToolStripMenuItem("语音音量");
            foreach(int value in new[]{0,25,50,75,100})
            {
                int level=value;
                var item=new ToolStripMenuItem(level+"%") { Checked=audio.Volume==level };
                item.Click+=delegate { SetVoiceVolume(level); };
                volume.DropDownItems.Add(item);
            }
            var sensitivity=new ToolStripMenuItem("滑动灵敏度");
            foreach(int value in new[]{5,10,18})
            {
                int limit=value;
                var item=new ToolStripMenuItem(value==5?"高":value==10?"标准":"低") {Checked=surface.DragThreshold==value};
                item.Click+=delegate { surface.DragThreshold=limit; };
                sensitivity.DropDownItems.Add(item);
            }
            menu.Items.Add(sensitivity);
            var poses=new ToolStripMenuItem("待机姿态");
            foreach(var clip in model.Clips.Where(c=>spine ? model.SpineEngine.IsKnownIdle(c.Label) : CubismModel.IsIdle(c.Label)))
            {
                string idle=clip.Label;
                var option=new ToolStripMenuItem(idle) { Checked=currentIdle==idle };
                option.Click+=delegate {
                    surface.CancelGesture();
                    NoteUserInput();
                    ResetInteraction();
                    StartClip(idle,null,false);
                    if (spine) SaveSpine(idle);
                };
                poses.DropDownItems.Add(option);
            }
            if (spine) poses.DropDownItems.Add("恢复默认姿态", null, delegate { ResetSpinePose(); });
            if(poses.DropDownItems.Count>1) menu.Items.Add(poses);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(volume);
            menu.Items.Add("选择动作音效目录…",null,delegate {
                using(var dlg=new FolderBrowserDialog { Description="选择包含与动作同名的 PCM 16 位 WAV 文件的目录",ShowNewFolderButton=false })
                    if(dlg.ShowDialog(this)==DialogResult.OK) effectsFolder=dlg.SelectedPath;
            });
            if(effectsFolder!=null) menu.Items.Add("关闭动作音效",null,delegate {effect.Dispose(); effectsFolder=null;});
            var musicMenu=new ToolStripMenuItem("背景音乐");
            musicMenu.DropDownItems.Add("选择本地 MP3 / WAV…",null,delegate {OpenTrack();});
            musicMenu.DropDownItems.Add("按皮肤匹配本地音乐目录…",null,delegate {
                using(var dlg=new FolderBrowserDialog {Description="匹配游戏曲名、bgm-曲名或皮肤资源名的 MP3 / WAV",ShowNewFolderButton=false})
                {
                    if(dlg.ShowDialog(this)!=DialogResult.OK) return;
                    var file=FindTrack(dlg.SelectedPath,SkinKey,AppConfig.Load().GalleryData);
                    if(file==null) ShowNotice("目录中没有匹配的本地音乐。");
                    else PlayTrack(file);
                }
            });
            menu.Items.Add(musicMenu);
            if(track!=null) musicMenu.DropDownItems.Add("停止 · "+trackName,null,delegate {CloseTrack();});
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("导出动态壁纸 · 4K 60 FPS…",null,delegate { ExportWallpaper(); });
            menu.Show(button,new Point(button.Width,button.Height),ToolStripDropDownDirection.BelowLeft);
        }

        private readonly VoicePlayer effect=new VoicePlayer();
        private string effectsFolder;


        private void StartEffect(string action)
        {
            effect.Dispose();
            if(effectsFolder==null || profile==null || profile.Muted || string.IsNullOrEmpty(action) ||
                !System.Text.RegularExpressions.Regex.IsMatch(action,"^[A-Za-z0-9_-]+$")) return;
            string file=Path.Combine(effectsFolder,action+".wav");
            if(!File.Exists(file)) return;
            try { effect.Volume=audio.Volume; effect.Open(action,file,0); }
            catch(Exception ex) { effect.Dispose(); ShowNotice(ex.Message); }
        }

        private void ReplayGreeting(string login)
        {
            NoteUserInput();
            surface.CancelGesture();
            StopVoice();
            ResetInteraction();
            timedStage=null;
            StartClip(login,null,true);
        }

        private bool greetingChecked;
        private async void WaitForGreeting()
        {
            // A missing voice archive must not hold the entrance animation indefinitely.
            await System.Threading.Tasks.Task.Delay(1200);
            if(!IsDisposed && !Disposing) PlayGreeting();
        }

        private void PlayGreeting()
        {
            if(greetingChecked) return;
            greetingChecked=true;
            if (interacted || !playing || BusyWithInput || once) return;
            string login = OpeningClip(Opening);
            if (login.Length > 0 && !CubismModel.IsIdle(login)) StartClip(login, null, true);
        }

        private void Tap(TouchZone zone)
        {
            interacted = true;
            if (surface.EditMode) return;
            if (zone != null) TriggerZone(zone);
            else if (surface.ShowZones) ShowNotice("未点中区域，可在面板中移动触点");
        }

        private bool IsWaitingClip(string label)
        {
            if (spine) return model.SpineEngine.IsKnownIdle(label);
            if (clips.SelectedIndex == 0 || CubismModel.IsIdle(label)) return true;
            return profile != null && profile.States != null && profile.States.After != null &&
                profile.States.After.ContainsValue(label);
        }

        private DateTime spineCaptionUntil, spineFaceUntil;

        private void ApplySpineFace(string cue)
        {
            var engine = model.SpineEngine;
            string face = ExpressionCatalog.GetExpression(engine.Key, cue, oath.Checked);
            model.OverlayExpression(engine.MapExpression(face));
            spineFaceUntil = DateTime.UtcNow.AddSeconds(3);
        }

        private void SpineVoice(string voice, string title)
        {
            StopVoice();
            automaticCue = voice;
            activeCue = null;
            PrepareVoice(null, false);
            if (audio.Cue != null)
            {
                touchVoiceStart = timeOffset + clock.Elapsed.TotalSeconds;
                SyncVoice(playing, true);
            }
            else
            {
                captionCue = VoiceLibrary.CueName(voice) + VoiceSource.Suffix(modelPath);
                caption = VoiceSource.Subtitle(modelPath, captionCue) ?? "";
                captionEnd = 0;
                spineCaptionUntil = DateTime.UtcNow.AddSeconds(Math.Max(3, caption.Length / 4f));
                ApplySpineFace(captionCue);
            }
            ShowNotice(title + " · 语音互动（保持 " + currentIdle.ToUpperInvariant() + " 待机）");
        }

        private void SaveSpine(string idle)
        {
            var engine = model.SpineEngine;
            try
            {
                SpineStateStore.Save(engine.Key, idle == null ? null :
                    new SpineSavedState { Idle = idle, Skin = engine.CurrentSkin });
            }
            catch (Exception ex) { ShowNotice("无法保存姿态 " + ex.Message); }
        }

        private void ResetSpinePose()
        {
            surface.CancelGesture();
            NoteUserInput();
            ResetInteraction();
            StartClip(model.SpineEngine.HomeIdle, null, false);
            SaveSpine(null);
        }

        private void RestoreSpine()
        {
            var engine = model.SpineEngine;
            try
            {
                var saved = SpineStateStore.Load(engine.Key);
                if (saved == null) return;
                bool idle = !string.IsNullOrEmpty(saved.Idle) && engine.IsKnownIdle(saved.Idle) &&
                    model.Clips.Any(c => c.Label == saved.Idle);
                bool skin = !string.IsNullOrEmpty(saved.Skin) && model.HasSkin(saved.Skin);
                if (!idle && !skin) return;
                greetingChecked = true;
                StartClip(idle ? saved.Idle : engine.HomeIdle, null, false);
                if (skin && saved.Skin != engine.CurrentSkin)
                {
                    model.SetSkin(saved.Skin);
                    engine.RefreshZones();
                    SelectMotion();
                }
                ShowNotice("已恢复上次状态 · " + currentIdle.ToUpperInvariant() + " 待机");
            }
            catch (Exception ex) { ShowNotice("无法恢复姿态 " + ex.Message); }
        }

        private void ExecuteSpineTrigger(TouchZone zone, SpineTriggerResult result)
        {
            interacted = true;
            if (result.VoiceOnly)
            {
                SpineVoice(result.VoiceEvent, zone.Name);
                return;
            }
            bool change = result.NextIdle != currentIdle || !string.IsNullOrEmpty(result.SkinChange);
            if (!string.IsNullOrEmpty(result.SkinChange)) model.SetSkin(result.SkinChange);
            if (change) SaveSpine(result.NextIdle);
            if (string.IsNullOrEmpty(result.Action))
            {
                StartClip(result.NextIdle, zone.Cue, false);
                return;
            }
            SwitchClip(result.Action, zone.Cue, true, 0, 0, result.VoiceEvent);
            nextIdle = result.NextIdle;
            ShowNotice(result.Notice);
        }

        private bool CanStartGesture(TouchZone zone)
        {
            return !surface.InTransition && (zone == null ||
                (!zone.Inactive && (!zone.SceneBound || zone.Center(model).HasValue)));
        }

        private void TouchWithoutMotion(TouchZone zone, string cue)
        {
            // A voice-only tap must not replay the waiting loop as a one-shot.
            if (profile.Muted || voices == null || string.IsNullOrEmpty(cue) || !voices.Files.ContainsKey(cue))
            {
                ShowNotice(zone.Name + " · 当前没有可播放的动作或语音");
                return;
            }
            audio.Dispose();
            captionCue = null;
            activeCue = cue;
            automaticCue = null;
            PrepareVoice(cue, false);
            if (audio.Cue == null) return;
            touchVoiceStart = timeOffset + clock.Elapsed.TotalSeconds;
            if (duration > 0) Play(true);
            else
            {
                try { audio.Sync(0, true, true); }
                catch (Exception ex) { audio.Dispose(); ShowNotice(ex.Message); }
            }
        }

        private void TriggerZone(TouchZone zone) { ApplyZone(zone, false); }

        private void ApplyZone(TouchZone zone, bool draggingInput)
        {
            if (HandleTargetTap(zone)) return;
            if (zone == null || !CanStartGesture(zone)) return;
            if (spine)
            {
                if (once && nextIdle != currentIdle) return;
                SpineTriggerResult trigger;
                if (model.SpineEngine.TryTrigger(zone, false, out trigger))
                {
                    ExecuteSpineTrigger(zone, trigger);
                    return;
                }
                var capability = model.SpineEngine.GetCapability(zone);
                if (capability != ZoneCapability.Click && capability != ZoneCapability.ClickAndDrag) return;
            }
            interacted = true;
            var live = model as CubismModel;
            clickSequence.Ensure(live, profile);
            interactionEvents.Ensure(live, profile);
            int cell = interactionEvents.BoardCell(zone);
            if (cell >= 0)
            {
                if (!zone.Center(model).HasValue) return;
                string summary;
                string outcome = profile.States.Board.Move(cell, out summary);
                if (outcome != null) StartClip(outcome, zone.Cue, true);
                else DrawTime(lastFrame);
                ShowNotice(summary);
                return;
            }
            var hold = interactionEvents.Hold(zone);
            if (hold != null && hold.ReleaseAction != null) return;
            if (!draggingInput && !interactionEvents.CanTrigger(zone)) return;
            if (!zone.ManualClick && interactionEvents.Movement(zone) != null)
            {
                ShowNotice(zone.Name + " · 请来回拖动");
                return;
            }
            string conditional = interactionEvents.ConditionalClick(zone);
            if (conditional != null)
            {
                if (conditional.Length > 0) StartClip(conditional, zone.Cue, true);
                else
                {
                    if (!playing) Play(true);
                    ShowNotice(zone.Name + " · 尚未满足触发条件");
                }
                return;
            }
            string sequenceAction;
            var sequenceRule = clickSequence.Select(zone, out sequenceAction);
            if (sequenceRule != null)
            {
                if (sequenceAction == null) return;
                if (sequenceAction.Length != 0)
                {
                    SwitchClip(sequenceAction, zone.Cue, true, 0);
                    if (duration <= 0 || !string.Equals(clips.Text, sequenceAction, StringComparison.OrdinalIgnoreCase)) return;
                }
                else if (!string.IsNullOrEmpty(zone.Cue)) TouchWithoutMotion(zone, zone.Cue);
                int stage = clickSequence.Advance(sequenceRule, sequenceAction);
                if (!draggingInput) interactionEvents.Applied(zone);
                controlTime = clock.Elapsed.TotalSeconds;
                if (!playing) Play(true);
                DrawTime(lastFrame);
                interactionNotice = zone.Name + " · 阶段 " + (stage + 1) + " / " + sequenceRule.Sequence.Length;
                ShowNotice(interactionNotice);
                return;
            }
            string automatic;
            if (live != null && live.Engine.Select(zone, out automatic))
            {
                if (!live.Engine.AppliedClick) return;
                if (!playing) Play(true);
                if (!string.IsNullOrEmpty(automatic) && (interactionEvents.Allows(automatic) ||
                    live != null && live.Engine.ReturnsHome(zone) && string.Equals(automatic, "idle", StringComparison.OrdinalIgnoreCase)))
                    StartClip(automatic, zone.Cue, !CubismModel.IsIdle(automatic));
                else DrawTime(lastFrame);
                interactionEvents.Applied(zone);
                return;
            }
            if (zone.ManualClick && string.IsNullOrEmpty(zone.Click) && string.IsNullOrEmpty(zone.Cue)) return;
            var toggle = profile.SwitchFor(zone, live);
            if (toggle != null && live != null && live.ToggleParameter(toggle))
            {
                if (toggle.Horizontal != null) live.ToggleParameter(toggle.Horizontal);
                if (!draggingInput) interactionEvents.Applied(zone);
                controlTime = clock.Elapsed.TotalSeconds;
                if (!playing) Play(true);
                DrawTime(lastFrame);
                ShowNotice(zone.Name + " · 已切换");
                return;
            }
            string cue = zone.Cue;
            string preferred = null;
            if (string.IsNullOrEmpty(cue))
            {
                if (zone.Name == "摸头") preferred = "touch_head";
                if (zone.Name == "普通触摸") preferred = "touch_body";
                if (zone.Name == "特殊触摸") preferred = "touch_special";
            }
            string focus = profile.FocusIdle(model, zone);
            if (focus != null)
            {
                if (focus.Length == 0)
                {
                    ShowNotice(zone.Name + " · 缺少目标待机动作");
                    return;
                }
                string previous = currentIdle;
                if (live != null && focus != previous) live.FinishTransition();
                SwitchClip(focus, cue, false, 0, 0, preferred);
                if (!draggingInput && clips.Text == focus && focus != previous) interactionEvents.Applied(zone);
                if (currentIdle == focus && focus != previous && focus != model.Clips[0].Label)
                    idleFallback = previous;
                ShowNotice(zone.Name + " · " + focus);
                return;
            }
            string action = profile.ResolveClick(model, zone);
            if (string.IsNullOrEmpty(action) && string.IsNullOrEmpty(zone.Cue)) action = zone.Drag;
            if (string.IsNullOrEmpty(action) ||
                (string.Equals(action, clips.Text, StringComparison.OrdinalIgnoreCase) && IsWaitingClip(action)))
            {
                if (string.IsNullOrEmpty(cue) && preferred != null && voices != null)
                    cue = voices.Match(preferred, null);
                TouchWithoutMotion(zone, cue);
                return;
            }
            if (!zone.ManualClick && !zone.ManualDrag && !interactionEvents.Allows(action) &&
                !(live != null && live.Engine.ReturnsHome(zone) && string.Equals(action, "idle", StringComparison.OrdinalIgnoreCase)))
            {
                ShowNotice("当前状态下无法触发，请先复原互动开关");
                return;
            }
            string label = action == "touch_body" && zone.IsDrag() ? "普通触摸（备用）" : action;
            string message = zone.Name + " · " + (string.IsNullOrEmpty(label) ? cue : label);
            ShowNotice(message);
            if (spine) action = model.SpineEngine.MapExpression(action);
            SwitchClip(action, cue, true, 0, 0, preferred);
            if (!draggingInput && duration > 0 && string.Equals(clips.Text, action, StringComparison.OrdinalIgnoreCase)) interactionEvents.Applied(zone);
            if (notice.Text == message) interactionNotice = message;
        }

        private void DragMotion(TouchZone pressed, PointF from, PointF to, bool finished)
        {
            if (TargetedTimer)
            {
                ExpireTargetTimer();
                return;
            }
            if (!draggingModel && !CanStartGesture(pressed)) return;
            if (spine)
            {
                if (pressed == null || (once && nextIdle != currentIdle) || (from == to && !finished)) return;
                SpineTriggerResult trigger;
                if (model.SpineEngine.TryTrigger(pressed, true, out trigger))
                {
                    surface.CancelGesture();
                    ExecuteSpineTrigger(pressed, trigger);
                }
                else if (pressed.ManualDrag && !string.IsNullOrEmpty(pressed.Drag) && !model.SpineEngine.Blocked(pressed.Drag))
                {
                    surface.CancelGesture();
                    StartClip(pressed.Drag, pressed.Cue, true);
                }
                return;
            }
            var source = model as CubismModel;
            if (source != null && !source.IsLegacy && !L2dRuleEngine.CanDrag(source.Engine.GetCapability(pressed))) return;
            var hold = interactionEvents.Hold(pressed);
            if (!draggingModel && hold != null && hold.ReleaseAction != null && !pressed.ManualDrag) return;
            if (!draggingModel && interactionEvents.BoardCell(pressed) >= 0 && !pressed.ManualDrag) return;
            if (!draggingModel && (pressed == null || !pressed.ManualDrag) && interactionEvents.IsConditional(pressed))
            {
                if (finished) ApplyZone(pressed, false);
                return;
            }
            interacted = true;
            float dx = to.X - from.X, dy = to.Y - from.Y;
            var movement = !draggingModel ? interactionEvents.Movement(pressed) : null;
            if (movement != null)
            {
                if (once) return;
                string action;
                if (interactionEvents.Move(movement, dx, dy, finished, out action))
                {
                    if (action != null)
                    {
                        surface.CancelGesture();
                        StartClip(action, pressed.Cue, true);
                    }
                    else DrawTime(lastFrame);
                    return;
                }
            }
            if (!draggingModel)
            {
                // ModelPoint already removed the live zoom, viewport and translation.
                if (source != null)
                {
                    float scale = Math.Min(1920f / source.Size.X, 1080f / source.Size.Y);
                    if (source.Engine.Drag(pressed, dx * source.Size.X * scale, -dy * source.Size.Y * scale, finished))
                    {
                        DrawTime(lastFrame);
                        if (!playing) Play(true);
                        return;
                    }
                }
                var zone = pressed;
                var toggle = profile.DragSwitch(zone, source);
                if (toggle != null && profile.States != null && profile.States.Drags != null &&
                    zone.Drawable != null && profile.States.Drags.ContainsKey(zone.Drawable) &&
                    !string.IsNullOrEmpty(zone.Drag)) toggle = null;
                if (toggle != null && model is CubismModel)
                {
                    if (toggle.DragAxis != 0 && toggle.Steps != null)
                    {
                        float distance = Math.Abs(toggle.DragAxis) == 1 ? -dy : dx;
                        if (toggle.DragAxis < 0) distance = -distance;
                        ((CubismModel)model).DragParameter(toggle, distance / .22f, finished);
                        if (toggle.Horizontal != null)
                            ((CubismModel)model).DragParameter(toggle.Horizontal, dx / .22f, finished);
                        controlTime = clock.Elapsed.TotalSeconds;
                        DrawTime(lastFrame);
                        if (finished && !playing) Play(true);
                    }
                    else if (finished) ApplyZone(zone, true);
                    return;
                }
                string drag = zone == null ? "" : zone.Drag;
                string directional = profile.DirectionalDrag(model as CubismModel, zone, dx, dy);
                if (directional != null) drag = directional;
                if (source != null && string.IsNullOrEmpty(drag)) return;
                if (string.IsNullOrEmpty(drag))
                {
                    if (zone != null && !string.IsNullOrEmpty(zone.Click))
                    {
                        if (finished) ApplyZone(zone, true);
                        return;
                    }
                    var choices = model.Clips.Where(c => c.Label.StartsWith("touch_drag") ||
                        c.Label.StartsWith("drag") || c.Label.StartsWith("tuozhuai")).ToList();
                    if (choices.Count == 0)
                    {
                        if (finished) Tap(zone);
                        return;
                    }
                    int direction = Math.Abs(dx) > Math.Abs(dy) ? (dx > 0 ? 0 : 1) : (dy > 0 ? 2 : 3);
                    drag = choices[direction % choices.Count].Label;
                }
                if (zone != null && !zone.ManualDrag && !interactionEvents.Allows(drag)) return;
                if (InteractionProfile.Find(model, drag).Length == 0 ||
                    (string.Equals(drag, clips.Text, StringComparison.OrdinalIgnoreCase) && IsWaitingClip(drag)))
                {
                    if (finished && zone != null) ApplyZone(zone, true);
                    return;
                }
                StartClip(drag, null, true);
                // A missing or damaged action may have returned us to idle.
                // Never scrub that replacement or retry on each pointer move.
                if (duration <= 0 || !string.Equals(clips.Text, drag, StringComparison.OrdinalIgnoreCase))
                {
                    surface.CancelGesture();
                    return;
                }
                Play(false);
                // Scrubbing must display the selected axis immediately, without a time-based blend.
                if (directional != null) ((CubismModel)model).BeginBlend(0);
                draggingModel = true;
            }
            var live = model as CubismModel;
            float limit = live != null && live.IsParameter(clips.Text) ? 0.4f : 0.96f;
            Seek((int)(Math.Min(limit, Math.Sqrt(dx * dx + dy * dy) / 0.32) * position.Maximum));
            if (finished)
            {
                draggingModel = false;
                Play(true);
            }
        }

        private DateTime linkedRevision;
        private InteractionProfile ReadProfile(PreviewModel model)
        {
            var defaults = InteractionProfile.Defaults(model, modelPath);
            if (!File.Exists(ProfilePath)) return defaults;
            var saved = InteractionProfile.Load(ProfilePath);
            saved.Upgrade(model, modelPath);
            if (spine) saved.ReconcileSpine(defaults, model);
            else saved.Reconcile(defaults, (CubismModel)model);
            // An automatic migration is not a user edit in a second preview.
            saved.Remember();
            return saved;
        }

        internal int MultisampleSamples { get { return surface.MultisampleSamples; } }

        private string EarlyLoadingTitle()
        {
            string id = spine ? SkinScanner.SpineName(modelPath) : Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(modelPath));
            string key = id.EndsWith("_hx", StringComparison.OrdinalIgnoreCase) ? id.Substring(0, id.Length - 3) : id;
            return NameMapping.CleanDisplayName(SkinPairs.Title(key) ?? id);
        }

        private PreviewModel OpenModelSource()
        {
            return spine ? SpineRuntime.Open(modelPath) : new CubismModel(modelPath);
        }

        public void LoadModel()
        {
            if (model != null) return;
            SetLoadingChrome(false);
            AttachLoadedModel(PrepareModel(CancellationToken.None));
        }

        private void SetLoadingChrome(bool hidden)
        {
            if (loadingChromeHidden == hidden) return;
            loadingChromeHidden = hidden;
            SetDrawerOpen(drawerOpen, true);
            previewLayout.SuspendLayout();
            try
            {
                foreach (int row in chromeRows)
                {
                    if (hidden) previewLayout.RowStyles[row].Height = 0;
                    Control part = previewLayout.GetControlFromPosition(0, row);
                    if (part != null)
                    {
                        part.Visible = !hidden;
                    }
                }
                if (!hidden) responsive();
            }
            finally { previewLayout.ResumeLayout(true); }
            previewLayout.PerformLayout();
            // TableLayoutPanel gives even a zero-height Fill cell a one-pixel minimum.
            if (hidden) bar.Height = captions.Height = bottom.Height = 0;
        }

        private void PrepareLoading()
        {
            if (loadingChromeHidden) return;
            SetLoadingChrome(true);
            surface.BeginLoading(EarlyLoadingTitle(), spine ? "正在读取 Spine 骨架与贴图…" : "正在读取 Live2D 模型与贴图…");
        }

        protected override void OnLoad(EventArgs e)
        {
            // Prepare before the first WM_PAINT, including embedded Plus views.
            if (model == null) PrepareLoading();
            else responsive();
            base.OnLoad(e);
        }

        internal LoadingFadeCover FadeIntoLoading()
        {
            return LoadingFadeCover.Freeze(this, surface.CaptureLoadingSnapshot, true);
        }

        private sealed class PreparedModel
        {
            internal PreviewModel Source;
            internal InteractionProfile Profile;
            internal string Warning;
            internal DateTime Revision;
        }

        // Keep the source private to the worker until the UI takes ownership.
        private PreparedModel PrepareModel(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var prepared = new PreparedModel { Source = OpenModelSource() };
            try
            {
                token.ThrowIfCancellationRequested();
                prepared.Revision = LiveCatalog.Revision;
                try { prepared.Profile = ReadProfile(prepared.Source); }
                catch (Exception ex)
                {
                    prepared.Profile = InteractionProfile.Defaults(prepared.Source, modelPath);
                    prepared.Warning = "触摸设置读取失败，使用默认区域。 " + ex.Message;
                }
                token.ThrowIfCancellationRequested();
                var cubism = prepared.Source as CubismModel;
                if (cubism != null) cubism.PrepareIdleIndex(prepared.Profile.States);
                return prepared;
            }
            catch
            {
                prepared.Source.Dispose();
                throw;
            }
        }

        internal async Task LoadModelAsync(CancellationToken token)
        {
            if (model != null) return;
            if (loadingModel) throw new InvalidOperationException("模型正在载入。");
            loadingModel = true;
            clips.Enabled = pause.Enabled = position.Enabled = false;
            // Other controls (including the interaction toggles) also require a bound profile.
            previewLayout.Enabled = false;
            try
            {
                PrepareLoading();
                PreparedModel created = await Task.Run(() => PrepareModel(token), token);
                // The form can close between decoding and resuming on the UI thread.
                if (token.IsCancellationRequested || IsDisposed || Disposing)
                {
                    created.Source.Dispose();
                    throw new OperationCanceledException(token);
                }
                try
                {
                    loadingCover = LoadingFadeCover.Freeze(this, surface.CaptureLoadingSnapshot);
                    SetLoadingChrome(false);
                    previewLayout.Enabled = true;
                    loadingModel = false;
                    PreparedModel ready = created;
                    created = null; // AttachLoadedModel assumes ownership even if initialization fails.
                    AttachLoadedModel(ready);
                    surface.Render();
                    previewLayout.Update();
                    if (loadingCover != null) loadingCover.Fade(240);
                }
                catch
                {
                    if (created != null) created.Source.Dispose();
                    if (loadingCover != null) loadingCover.Dispose();
                    throw;
                }
            }
            finally
            {
                loadingModel = false;
                if (!surface.IsDisposed && !surface.Disposing) surface.StopLoading();
                if (loadingChromeHidden && !IsDisposed && !Disposing)
                {
                    SetLoadingChrome(false);
                    previewLayout.Enabled = true;
                }
            }
        }

        private void AttachLoadedModel(PreparedModel prepared)
        {
            model = prepared.Source;
            try { InitializePreview(prepared); }
            catch
            {
                model = null;
                surface.StopLoading();
                surface.Dispose();
                prepared.Source.Dispose();
                throw;
            }
        }

        private void InitializePreview(PreparedModel prepared)
        {
            var cubism = model as CubismModel;
            if (cubism != null)
            {
                interactionEvents = cubism.Engine.Events;
                clickSequence = cubism.Engine.Sequence;
            }
            surface.Initialize(model);
            entryButton.Enabled = OpeningClip(OpeningMode.ManualReplay).Length > 0;
            UpdatePreviewTitle();
            foreach (var clip in model.Clips) clips.Items.Add(clip);
            clips.Enabled = clips.Items.Count > 0;
            programmatic = true;
            try { if (clips.Enabled) clips.SelectedIndex = 0; }
            finally { programmatic = false; }
            SelectMotion();
            ResetInteraction();
            linkedRevision = prepared.Revision;
            profile = prepared.Profile;
            if (prepared.Warning != null) ShowNotice(prepared.Warning);
            binding = true;
            try { oath.Checked = VoiceSource.IsOathed(modelPath); }
            catch (Exception ex) { ShowNotice("无法读取誓约设置。 " + ex.Message); }
            finally { binding = false; }
            UpdateOath();
            BindProfile();
            if (spine) RestoreSpine();
            var loaded = model as CubismModel;
            clickSequence.Ensure(loaded, profile, true);
            interactionEvents.Ensure(loaded, profile, true);
            if (loaded != null)
            {
                var entry = loaded.RuleEntry;
                if (entry != null && entry.Tips != null)
                    surface.Tips = SkinTags.CompiledTips(entry.Tips);
                else
                {
                    var metadata = LiveCatalog.Get(loaded.Key);
                    if (metadata != null) surface.Tips = SkinTags.ReadTips(AppConfig.Load().GalleryData, metadata.SkinId);
                }
            }
            if (loaded != null && loaded.MissingMotions.Count > 0)
            {
                string warning = "缺少动作文件 " + string.Join("、", loaded.MissingMotions.ToArray());
                ShowNotice(warning);
                tips.SetToolTip(clips, warning);
            }
        }

        internal void CompleteInteractiveStartup()
        {
            if (startupCompleted || model == null || IsDisposed || Disposing) return;
            startupCompleted = true;
            if (ChangeForm != null)
            {
                responsive();
                formButton.Visible = true;
            }
            if (StartImmersive) SetImmersive(true);
            if (!spine) WatchConfig();
            if (spine && SkinScanner.SpineName(modelPath).StartsWith("cg_",StringComparison.OrdinalIgnoreCase)) return;
            if (Opening == OpeningMode.FormSwitch)
            {
                PlayGreeting();
                interactionNotice = "已切换至" + FormLabel + (once ? " · 正在播放入场动画，可从左下角动作列表切至待机，或点击「入场」重播" : "");
                ShowNotice(interactionNotice);
            }
            if (!profile.Muted) { FetchAudio(null, false); WaitForGreeting(); }
            else PlayGreeting();
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (DeferShownLoad || IsDisposed || Disposing) return;
            try
            {
                if (model == null)
                {
                    loadCancel = new CancellationTokenSource();
                    await LoadModelAsync(loadCancel.Token);
                }
                CompleteInteractiveStartup();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing) return;
                MessageBox.Show(this, ex.Message, spine ? "动态立绘预览失败" : "Live2D 预览失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        private async void WatchConfig()
        {
            // The main window may still be downloading the catalog when preview starts.
            while (!IsDisposed && !Disposing)
            {
                await System.Threading.Tasks.Task.Delay(3000);
                if (IsDisposed || Disposing) return;
                if (linkedRevision == LiveCatalog.Revision) continue;
                ShowNotice("互动配置已更新，重新打开预览后生效。");
                return;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                if (loadingCover != null) loadingCover.Dispose();
                if (loadCancel != null)
                {
                    loadCancel.Cancel();
                    loadCancel.Dispose();
                    loadCancel = null;
                }
                // Do not finish a captured drag after the model has been released.
                surface.CancelGesture();
                backgroundVersion++;
                surface.SetBackdrop(null);
                CloseTrack();
                effect.Dispose();
                CloseMotionPicker();
                drawerTimer.Dispose();
                if (pageFade != null) pageFade.Dispose();
                DisposeImmersive();
                playing = false;
                if (pacer != null) { pacer.Dispose(); pacer = null; }
                timer.Dispose();
                rateMenu.Dispose();
                qualityMenu.Dispose();
                audio.Dispose();
                tips.Dispose();
                if (model != null) model.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

