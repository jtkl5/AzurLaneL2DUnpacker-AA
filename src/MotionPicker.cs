using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    internal sealed partial class LivePreviewForm
    {
        private MotionSelector motionSelector;

        private Control MotionPicker()
        {
            if (motionSelector == null || motionSelector.IsDisposed)
            {
                motionSelector = new MotionSelector(clips);
                Disposed += delegate { if (motionSelector != null) motionSelector.Dispose(); };
            }
            return motionSelector;
        }

        internal bool MotionPickerOpen { get { return motionSelector != null && motionSelector.IsOpen; } }
        internal void CloseMotionPicker() { if (motionSelector != null) motionSelector.ClosePicker(); }
        internal void RefreshMotionPicker() { if (motionSelector != null) motionSelector.RefreshSource(); }
        internal void OpenMotionPicker()
        {
            MotionPicker();
            motionSelector.OpenPicker();
        }

        // The original combo owns all items and selection. Entries retain its exact index.
        private sealed class MotionSelector : Control
        {
            private readonly ComboBox source;
            private readonly ToolStripDropDown popup;
            private readonly ToolStripControlHost host;
            private readonly Panel panel;
            private readonly TextBox search;
            private readonly ListBox list;
            private readonly Label empty, caption;
            private readonly Font titleFont;
            private readonly Font detailFont;
            private readonly StateTransition transition;
            private int Px(int dip) { return PreviewTheme.Px(this, dip); }
            private bool disposed;
            private int itemCount = -1;
            private string selectedText;
            private readonly ToolTip tip;
            private static readonly Color Ink = PreviewTheme.InkPrimary;
            private static readonly Color Blue = PreviewTheme.Accent;

            private sealed class Entry
            {
                internal int Index;
                internal string Raw;
                internal string Meaning;
            }

            private sealed class PickerTextBox : TextBox
            {
                internal Func<Keys, bool> Command;
                protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
                { return Command != null && Command(keyData) || base.ProcessCmdKey(ref msg, keyData); }
            }

            private sealed class PickerListBox : ListBox
            {
                internal Func<Keys, bool> Command;
                protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
                { return Command != null && Command(keyData) || base.ProcessCmdKey(ref msg, keyData); }
            }

            private sealed class PickerPopup : ToolStripDropDown
            {
                internal Func<Keys, bool> Command;
                protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
                { return Command != null && Command(keyData) || base.ProcessCmdKey(ref msg, keyData); }
            }

            internal MotionSelector(ComboBox combo)
            {
                source = combo;
                transition = new StateTransition(this);
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
                TabStop = true;
                Cursor = Cursors.Hand;
                Size = new Size(260, 34);
                MinimumSize = new Size(100, 30);
                BackColor = Color.White;
                ForeColor = Ink;
                AccessibleName = "动作选择：按 Enter 展开，输入名称搜索";
                AccessibleRole = AccessibleRole.ComboBox;
                titleFont = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
                detailFont = new Font("Microsoft YaHei UI", 8F, FontStyle.Regular);
                Font = titleFont;
                Height = PreferredSize.Height;
                tip = new ToolTip { InitialDelay = 500, ReshowDelay = 100, AutoPopDelay = 8000 };

                panel = new Panel { BackColor = Color.White, Padding = new Padding(10), Size = new Size(360, 348) };
                search = new PickerTextBox { Command = HandlePickerKey, BorderStyle = BorderStyle.FixedSingle, Font = titleFont,
                    ForeColor = Ink, BackColor = PreviewTheme.AccentSoft, Location = new Point(10, 30), Width = 338,
                    AccessibleName = "搜索动作原名或中文含义" };
                caption = new Label { Text = "搜索动作名称或编号    ·    ↑ ↓ 选择    Enter 试播", ForeColor = Color.FromArgb(90, 111, 136),
                    BackColor = Color.White, Font = detailFont, AutoSize = true, Location = new Point(10, 8) };
                list = new PickerListBox { Command = HandlePickerKey, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed,
                    ItemHeight = 46, IntegralHeight = false, Font = titleFont, ForeColor = Ink,
                    BackColor = Color.White, Location = new Point(6, 63), Size = new Size(348, 276),
                    AccessibleName = "动作搜索结果" };
                empty = new Label { Text = "没有匹配的动作", ForeColor = Color.FromArgb(104, 122, 144),
                    TextAlign = ContentAlignment.MiddleCenter, Font = titleFont, BackColor = Color.White,
                    Location = new Point(10, 100), Size = new Size(338, 60), Visible = false };
                panel.Controls.Add(caption);
                panel.Controls.Add(search);
                panel.Controls.Add(list);
                panel.Controls.Add(empty);
                empty.BringToFront();
                host = new ToolStripControlHost(panel) { Margin = Padding.Empty, Padding = Padding.Empty,
                    AutoSize = false, Size = panel.Size };
                popup = new PickerPopup { Command = HandlePickerKey, Padding = new Padding(1), Margin = Padding.Empty,
                    AutoClose = true, BackColor = Color.FromArgb(204, 218, 235), DropShadowEnabled = true };
                popup.Renderer = new LightMenuRenderer();
                PreviewTheme.SmoothFadeMenu(popup);
                popup.Items.Add(host);
                popup.Closed += delegate { Invalidate(); };
                search.TextChanged += delegate { Filter(); };
                list.DrawItem += DrawEntry;
                list.MouseClick += delegate(object sender, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left && list.IndexFromPoint(e.Location) >= 0) Choose();
                };
                source.SelectedIndexChanged += SourceChanged;
                source.TextChanged += SourceChanged;
                source.EnabledChanged += SourceChanged;
                source.DataSourceChanged += SourceChanged;
                SourceChanged(this, EventArgs.Empty);
            }

            internal bool IsOpen { get { return !disposed && popup.Visible; } }

            internal void RefreshSource()
            {
                if (disposed || source.IsDisposed) return;
                SourceChanged(this, EventArgs.Empty);
                if (popup.Visible) Filter();
            }

            internal void ClosePicker() { if (!disposed && popup.Visible) popup.Close(); }

            internal void OpenPicker()
            {
                if (disposed || source.IsDisposed) return;
                SourceChanged(this, EventArgs.Empty);
                if (!Enabled || !Visible || !IsHandleCreated) return;
                if (popup.Visible) { search.Focus(); search.SelectAll(); return; }
                search.Clear();
                Filter();
                var screen = Screen.FromControl(this).WorkingArea;
                int width = Math.Min(Math.Max(Px(350), Width), Math.Max(200, screen.Width - 12));
                int availableAbove = PointToScreen(Point.Empty).Y - screen.Top - 8;
                int height = Math.Min(Px(348), Math.Max(Px(170), availableAbove));
                panel.Width = width;
                caption.Location = new Point(Px(10), Px(8));
                search.SetBounds(Px(10), caption.Bottom + Px(6), width - Px(20), search.PreferredHeight);
                list.ItemHeight = titleFont.Height + detailFont.Height + Px(14);
                int y = search.Bottom + Px(8);
                int count = Math.Max(1, (height - y - Px(7)) / list.ItemHeight);
                list.SetBounds(Px(6), y, width - Px(12), count * list.ItemHeight);
                height = list.Bottom + Px(7);
                panel.Height = height;
                host.Size = panel.Size;
                empty.SetBounds(Px(10), y, width - Px(20), Px(60));
                var point = PointToScreen(new Point(0, 0));
                point.X = Math.Max(screen.Left + 4, Math.Min(point.X, screen.Right - width - 6));
                point.Y = Math.Max(screen.Top + 4, point.Y - height - 4);
                popup.Show(point);
                search.Focus();
                Invalidate();
            }

            private void SourceChanged(object sender, EventArgs e)
            {
                if (disposed) return;
                bool changedItems = itemCount != source.Items.Count;
                itemCount = source.Items.Count;
                selectedText = source.Text;
                Enabled = source.Enabled && itemCount > 0;
                tip.SetToolTip(this, Meaning(selectedText) + "\n" + selectedText + "\nCtrl+F 搜索或切换动作");
                if (popup.Visible && changedItems) Filter();
                Invalidate();
            }

            private void Filter()
            {
                string query = search.Text.Trim();
                list.BeginUpdate();
                list.Items.Clear();
                int selected = -1;
                for (int i = 0; i < source.Items.Count; i++)
                {
                    string raw = source.GetItemText(source.Items[i]);
                    string meaning = Meaning(raw);
                    if (query.Length > 0 && raw.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        meaning.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (i == source.SelectedIndex) selected = list.Items.Count;
                    list.Items.Add(new Entry { Index = i, Raw = raw, Meaning = meaning });
                }
                if (list.Items.Count > 0) list.SelectedIndex = selected >= 0 ? selected : 0;
                empty.Visible = list.Items.Count == 0;
                list.EndUpdate();
            }

            private bool HandlePickerKey(Keys keys)
            {
                if ((keys & Keys.Modifiers) != Keys.None) return false;
                Keys code = keys & Keys.KeyCode;
                if (code == Keys.Escape) { ClosePicker(); Focus(); }
                else if (code == Keys.Enter) Choose();
                else if (code == Keys.Down || code == Keys.Up)
                {
                    if (list.Items.Count > 0)
                        list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1,
                            list.SelectedIndex + (code == Keys.Down ? 1 : -1)));
                }
                else return false;
                return true;
            }

            private void Choose()
            {
                var entry = list.SelectedItem as Entry;
                if (entry == null || entry.Index < 0 || entry.Index >= source.Items.Count) return;
                source.SelectedIndex = entry.Index;
                ClosePicker();
                Focus();
            }

            protected override void OnClick(EventArgs e) { base.OnClick(e); if (IsOpen) ClosePicker(); else OpenPicker(); }
            protected override void OnMouseEnter(EventArgs e) { transition.Set(true, false); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { transition.Set(false, false); base.OnMouseLeave(e); }
            protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
            protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
            protected override bool IsInputKey(Keys keyData)
            {
                if ((keyData & Keys.KeyCode) == Keys.Down || (keyData & Keys.KeyCode) == Keys.Up) return true;
                return base.IsInputKey(keyData);
            }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
                { OpenPicker(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) ClosePicker();
            }

            public override Size GetPreferredSize(Size proposedSize)
            {
                return new Size(Width, titleFont.Height + detailFont.Height + Px(10));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(PreviewTheme.BarBg);
                float t = IsOpen ? 1 : transition.Hot;
                PreviewTheme.Box(g, ClientRectangle, Px(9),
                    PreviewTheme.LerpColor(PreviewTheme.CardBg, PreviewTheme.CardHover, t),
                    Focused || IsOpen ? Blue : PreviewTheme.LerpColor(PreviewTheme.BorderMid, PreviewTheme.AccentBorder, t), 1);
                PreviewTheme.DrawList(g, new Rectangle(Px(10), (Height - Px(18)) / 2, Px(18), Px(18)), Blue);
                PreviewTheme.DrawTriangle(g, new Rectangle(Width - Px(22), (Height - Px(12)) / 2, Px(12), Px(12)),
                    Blue, ArrowDirection.Up);
                var color = Enabled ? Ink : Color.Gray;
                string raw = selectedText ?? "";
                string label = itemCount <= 0 ? "暂无动作" : Meaning(raw);
                int top = Math.Max(1, (Height - titleFont.Height - detailFont.Height) / 2);
                int width = Math.Max(10, Width - Px(60));
                const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
                TextRenderer.DrawText(g, label, titleFont, new Rectangle(Px(34), top, width, titleFont.Height), color, flags);
                TextRenderer.DrawText(g, raw, detailFont, new Rectangle(Px(34), top + titleFont.Height, width, detailFont.Height),
                    PreviewTheme.InkSecondary, flags);
            }

            private void DrawEntry(object sender, DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= list.Items.Count) return;
                var entry = (Entry)list.Items[e.Index];
                bool active = (e.State & DrawItemState.Selected) != 0;
                using (var brush = new SolidBrush(active ? PreviewTheme.AccentSoft : Color.White))
                    e.Graphics.FillRectangle(brush, e.Bounds);
                if (active)
                    using (var brush = new SolidBrush(Blue))
                        e.Graphics.FillRectangle(brush, e.Bounds.X, e.Bounds.Y, Px(3), e.Bounds.Height);
                var rect = new Rectangle(e.Bounds.X + Px(12), e.Bounds.Y + Px(6),
                    Math.Max(10, e.Bounds.Width - Px(22)), titleFont.Height);
                TextRenderer.DrawText(e.Graphics, entry.Meaning, titleFont, rect, Ink, PreviewTheme.LabelFlags);
                rect.Y += titleFont.Height + Px(2);
                rect.Height = detailFont.Height;
                TextRenderer.DrawText(e.Graphics, entry.Raw, detailFont, rect, PreviewTheme.InkSecondary, PreviewTheme.LabelFlags);
            }

            private static string Meaning(string raw)
            {
                if (string.IsNullOrEmpty(raw)) return "选择动作";
                string s = raw.ToLowerInvariant().Replace("-", "_");
                string meaning;
                if (s.Contains("touch_drag") || s.StartsWith("drag") || s.Contains("tuozhuai")) meaning = "拖动互动";
                else if (s.Contains("touch_idle")) meaning = "互动待机";
                else if (s.Contains("touch_body")) meaning = "身体触碰";
                else if (s.Contains("touch_head") || s.Contains("headtouch")) meaning = "摸头";
                else if (s.Contains("touch_special") || s.Contains("special_touch")) meaning = "特殊触碰";
                else if (s.Contains("touch")) meaning = "触碰互动";
                else if (s.Contains("idle") || s == "normal") meaning = "待机";
                else if (s.Contains("main")) meaning = "主界面互动";
                else if (s.Contains("mission_complete")) meaning = "任务完成";
                else if (s == "complete") meaning = "完成";
                else if (s == "effect") meaning = "特效";
                else if (s == "wedding") meaning = "誓约";
                else if (s.Contains("expedition")) meaning = "委托完成";
                else if (s.Contains("detail")) meaning = "查看详情";
                else if (s == "stand") meaning = "待机";
                else if (s.Contains("login") || s.Contains("enter")) meaning = "登录 / 登场";
                else if (s.Contains("home") || s.Contains("return")) meaning = "返回港区";
                else if (s.Contains("mission") || s.Contains("task")) meaning = "任务提醒";
                else if (s.Contains("mail")) meaning = "邮件提醒";
                else if (s.Contains("win") || s.Contains("victory")) meaning = "胜利";
                else if (s.Contains("lose") || s.Contains("defeat")) meaning = "失利";
                else if (s.Contains("skill")) meaning = "技能";
                else if (s.Contains("attack") || s.Contains("battle")) meaning = "战斗";
                else if (s.Contains("love") || s.Contains("oath") || s.Contains("marry")) meaning = "誓约 / 好感";
                else if (s.Contains("dance")) meaning = "舞蹈";
                else if (s.Contains("sleep")) meaning = "休息";
                else if (s.Contains("start")) meaning = "开始动作";
                else if (s.Contains("end")) meaning = "结束动作";
                else if (s.Contains("expression") || s.Contains("face")) meaning = "表情";
                else meaning = "自定义动作";
                int end = s.Length;
                int start = end;
                while (start > 0 && char.IsDigit(s[start - 1])) start--;
                if (start < end) meaning += " " + s.Substring(start);
                if (s.Contains("_loop")) meaning += " · 循环";
                else if (s.Contains("_start")) meaning += " · 开始";
                else if (s.Contains("_end")) meaning += " · 结束";
                return meaning;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !disposed)
                {
                    disposed = true;
                    source.SelectedIndexChanged -= SourceChanged;
                    source.TextChanged -= SourceChanged;
                    source.EnabledChanged -= SourceChanged;
                    source.DataSourceChanged -= SourceChanged;
                    popup.Close(); popup.Dispose();
                    tip.Dispose(); titleFont.Dispose(); detailFont.Dispose();
                    if (source.Parent == null && !source.IsDisposed) source.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
