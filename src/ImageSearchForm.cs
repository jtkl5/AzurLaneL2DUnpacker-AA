using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    internal sealed class ImageSearchForm : Form
    {
        private sealed class SearchLoadingView : Control
        {
            private readonly System.Windows.Forms.Timer animTimer =
                new System.Windows.Forms.Timer { Interval = LoadingArt.TickIntervalMs };
            private int animTick;

            internal SearchLoadingView()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = UiTheme.Bg;
                Dock = DockStyle.Fill;
                animTimer.Tick += delegate {
                    animTick = (animTick + 1) % LoadingArt.CycleTicks;
                    Invalidate(LoadingArt.GetPrayerTextCenteredBounds(ClientRectangle, BlockTop, PrayerScale));
                };
            }

            private int Px(int dip) { return PreviewTheme.Px(this, dip); }
            private readonly Font subStatusFont = UiTheme.F(8F, FontStyle.Regular);
            private int PrayerScale { get { return Math.Max(2, Px(2)); } }
            private int SubHeight { get { return Math.Max(Px(18), subStatusFont.Height + Px(2)); } }
            private int BlockTop { get { return LoadingArt.PrayerTop(ClientRectangle, PrayerScale, Px(10), SubHeight); } }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                if (Visible) animTimer.Start();
            }

            protected override void OnVisibleChanged(EventArgs e)
            {
                base.OnVisibleChanged(e);
                animTimer.Enabled = Visible && IsHandleCreated && !Disposing && !IsDisposed;
            }

            protected override void OnHandleDestroyed(EventArgs e)
            {
                animTimer.Stop();
                base.OnHandleDestroyed(e);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { animTimer.Stop(); animTimer.Dispose(); subStatusFont.Dispose(); }
                base.Dispose(disposing);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(BackColor);
                LoadingArt.DrawScan(e.Graphics, ClientRectangle, animTick, PrayerScale, BackColor.R < 128,
                    subStatusFont, "正在加载本地模型并查找相似角色…", Px(10), SubHeight, Px(12));
            }
        }

        readonly IList<ModelInfo> library;
        readonly PictureBox preview = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = UiTheme.Bg, Cursor = Cursors.Cross };
        readonly Label status = new Label { ForeColor = UiTheme.Muted, TextAlign = ContentAlignment.MiddleLeft };
        readonly Panel rows = new Panel();
        readonly Button run = UiTheme.MakeButton("查找候选", true, 106, 34);
        readonly Button reset = UiTheme.MakeButton("使用整图", false, 90, 34);
        CancellationTokenSource pending;
        Point anchor;
        Rectangle selection;
        bool dragging;
        internal ImageCandidate Selected { get; private set; }

        private int Px(int dip) { return PreviewTheme.Px(this, dip); }

        internal ImageSearchForm(IList<ModelInfo> models)
        {
            AppBrand.ApplyWindowIcon(this);
            library = models;
            Text = "以图搜角色  ·  实验性功能";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            BackColor = UiTheme.Card;
            ForeColor = UiTheme.TextColor;
            Font = UiTheme.F(9F, FontStyle.Regular);
            var select = UiTheme.MakeButton("选择图片…", false, 104, 34);
            var paste = UiTheme.MakeButton("粘贴图片", false, 92, 34);
            int gap = Px(8), left = Px(18);
            select.Location = new Point(left, Px(16));
            paste.Location = new Point(select.Right + gap, select.Top);
            reset.Location = new Point(paste.Right + gap, select.Top);
            int resultsLeft = reset.Right + Px(22);
            status.SetBounds(resultsLeft, Px(12), Px(432), Px(42));
            int width = (int)Math.Ceiling((status.Right + left) * 96.0 / PreviewTheme.Dpi(this));
            UiTheme.FitWindow(this, width, 502, width, 420, false);
            int bottom = Math.Max(Px(420), ClientSize.Height) - Px(18);
            run.Location = new Point(reset.Right - run.Width, bottom - run.Height);
            preview.SetBounds(left, Px(62), reset.Right - left, run.Top - Px(12) - Px(62));
            var hint = new Label { Text = "可拖动框选人物或脸部", ForeColor = UiTheme.Muted,
                TextAlign = ContentAlignment.MiddleLeft, Bounds = new Rectangle(left, run.Top, run.Left - gap - left, run.Height) };
            rows.SetBounds(resultsLeft, preview.Top, status.Width, run.Bottom - preview.Top);
            Controls.AddRange(new Control[] { select, paste, reset, run, preview, status, rows, hint });
            run.Enabled = reset.Enabled = false;
            select.Click += delegate {
                using (var dlg = new OpenFileDialog { Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp|所有文件|*.*",
                    Title = "选择本地单人图", RestoreDirectory = true })
                    if (dlg.ShowDialog(this) == DialogResult.OK) LoadFile(dlg.FileName);
            };
            paste.Click += delegate { PasteImage(); };
            reset.Click += delegate { ResetSelection(); };
            run.Click += delegate { Query(); };
            AllowDrop = true;
            DragEnter += (s,e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ?
                DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += delegate(object s, DragEventArgs e) {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Length == 1) LoadFile(paths[0]);
                else status.Text = "请一次拖入一张图片。";
            };
            preview.Paint += PaintPreview;
            preview.MouseDown += delegate(object s, MouseEventArgs e) {
                if (e.Button != MouseButtons.Left || !PhotoBounds().Contains(e.Location)) return;
                ResetSelection();
                dragging = true;
                anchor = e.Location;
            };
            preview.MouseMove += delegate(object s, MouseEventArgs e) {
                if (!dragging) return;
                selection = Rectangle.Intersect(PhotoBounds(), Rectangle.FromLTRB(
                    Math.Min(anchor.X, e.X), Math.Min(anchor.Y, e.Y), Math.Max(anchor.X, e.X), Math.Max(anchor.Y, e.Y)));
                preview.Invalidate();
            };
            preview.MouseUp += delegate {
                dragging = false;
                if (selection.Width < 6 || selection.Height < 6) ResetSelection();
                else reset.Enabled = true;
            };
            status.Text = "仅在本机处理。相似候选可能有误，请对照参考图。";
            ClearRows();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V)) { PasteImage(); return true; }
            if (keyData == Keys.Escape) { if (pending != null) Stop(); else Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void PaintPreview(object sender, PaintEventArgs e)
        {
            if (preview.Image == null)
                TextRenderer.DrawText(e.Graphics, "拖入单人图，或按 Ctrl + V 粘贴\nPNG · JPEG · BMP", Font,
                    preview.ClientRectangle, UiTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            else if (selection.Width > 0 && selection.Height > 0)
            {
                using (var shade = new SolidBrush(Color.FromArgb(110, 8, 20, 40)))
                {
                    e.Graphics.ExcludeClip(selection);
                    e.Graphics.FillRectangle(shade, PhotoBounds());
                    e.Graphics.ResetClip();
                }
                using (var border = new Pen(Color.White, Px(2))) e.Graphics.DrawRectangle(border, selection);
            }
        }

        Rectangle PhotoBounds()
        {
            var im = preview.Image;
            if (im == null) return Rectangle.Empty;
            float scale = Math.Min((float)preview.Width / im.Width, (float)preview.Height / im.Height);
            int w = Math.Max(1, (int)(scale * im.Width)), h = Math.Max(1, (int)(scale * im.Height));
            return new Rectangle((preview.Width-w)/2, (preview.Height-h)/2, w, h);
        }

        Bitmap Crop()
        {
            var im = (Bitmap)preview.Image;
            var view = PhotoBounds();
            var r = selection.Width > 0 && selection.Height > 0 ? selection : view;
            int x = (r.Left-view.Left)*im.Width/view.Width, y = (r.Top-view.Top)*im.Height/view.Height;
            int w = r.Width*im.Width/view.Width, h = r.Height*im.Height/view.Height;
            if (w < 8 || h < 8) throw new InvalidOperationException("选区过小，请重新框选。");
            return im.Clone(new Rectangle(x,y,w,h), PixelFormat.Format32bppArgb);
        }

        void ResetSelection()
        {
            if (pending != null) Stop();
            else ClearRows();
            reset.Enabled = dragging = false;
            selection = Rectangle.Empty;
            preview.Invalidate();
            status.Text = "相似候选仅供参考。换装和局部截图容易误判。";
        }

        void ReplaceImage(Image source)
        {
            if (source == null) throw new InvalidOperationException("剪贴板中没有可用位图。");
            if (Math.Min(source.Width, source.Height) < 8 || Math.Max(source.Width, source.Height) > 16000 ||
                (long)source.Width * source.Height > 24000000)
                throw new InvalidOperationException("图片需在 2400 万像素以内，边长 8 至 16000 像素。");
            var copy = new Bitmap(source);
            var old = preview.Image;
            preview.Image = copy;
            if (old != null) old.Dispose();
            ResetSelection();
            run.Enabled = true;
        }

        void PasteImage()
        {
            try { using (var image = Clipboard.GetImage()) ReplaceImage(image); }
            catch (InvalidOperationException ex) { status.Text = ex.Message; }
            catch (Exception) { status.Text = "无法读取剪贴板，请重新复制图片。"; }
        }

        void LoadFile(string path)
        {
            try
            {
                using (var file = File.OpenRead(path))
                {
                    if (file.Length > 32*1024*1024) throw new InvalidOperationException("请选择 32 MiB 以内的图片。");
                    int a = file.ReadByte(), b = file.ReadByte();
                    if (!((a == 137 && b == 80) || (a == 255 && b == 216) || (a == 66 && b == 77)))
                        throw new InvalidOperationException("仅支持 PNG、JPEG 和 BMP。");
                    file.Position = 0;
                    using (var image = Image.FromStream(file, false, false))
                    {
                        if (image.PropertyIdList.Contains(274))
                        {
                            int orientation = image.GetPropertyItem(274).Value[0];
                            int[] rotations = { 0,0,4,2,6,5,1,7,3 };
                            if (orientation > 1 && orientation <= 8) image.RotateFlip((RotateFlipType)rotations[orientation]);
                        }
                        ReplaceImage(image);
                    }
                }
            }
            catch (InvalidOperationException ex) { status.Text = ex.Message; }
            catch (Exception) { status.Text = "无法读取图片，请检查文件大小、格式和内容。"; }
        }

        void Stop()
        {
            if (pending == null) return;
            pending.Cancel();
            pending = null;
            ClearRows();
            run.Text = "查找候选";
            status.Text = "已取消查询。";
        }

        async void Query()
        {
            if (pending != null) { Stop(); return; }
            if (preview.Image == null) return;
            var request = pending = new CancellationTokenSource();
            run.Text = "取消查询";
            status.Text = "正在加载本地模型并查找相似角色…";
            try
            {
                using (var input = Crop())
                {
                    ShowLoadingRows();
                    var result = await Task.Run(() => ImageSearch.Run(input, request.Token));
                    if (pending != request || IsDisposed) return;
                    Render(result);
                }
            }
            catch (Exception ex)
            {
                if (pending != request || IsDisposed) return;
                ClearRows();
                status.Text = ex is InvalidOperationException || ex is TimeoutException ? ex.Message :
                    "查询失败，请检查本地组件和索引。" + ImageSearch.Setup;
            }
            finally
            {
                if (pending == request) { pending = null; run.Text = "查找候选"; }
                request.Dispose();
            }
        }

        void DisposeRows()
        {
            while (rows.Controls.Count > 0)
            {
                var control = rows.Controls[0];
                var box = control as PictureBox;
                if (box != null && box.Image != null) box.Image.Dispose();
                control.Dispose();
            }
        }

        private LoadingFadeCover reveal;

        void ShowLoadingRows()
        {
            if (reveal != null) reveal.Dispose();
            DisposeRows();
            rows.Controls.Add(new SearchLoadingView { Font = Font });
        }

        void ClearRows()
        {
            DisposeRows();
            rows.Controls.Add(new Label { Text = "查询后显示最多 5 个候选角色\n可从中选择已解包的角色查看皮肤",
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = UiTheme.Muted, BackColor = UiTheme.Bg });
        }

        void Render(ImageSearch result)
        {
            if (reveal != null) reveal.Dispose();
            reveal = rows.Controls.Count == 1 && rows.Controls[0] is SearchLoadingView
                ? LoadingFadeCover.FreezeControl(rows) : null;
            try { RenderRows(result); rows.Update(); }
            finally { if (reveal != null) reveal.Fade(160); }
        }

        private void RenderRows(ImageSearch result)
        {
            DisposeRows();
            status.Text = result.uncertain ? "无法确定，以下是相似候选。请对照参考图。" : "相似候选 · 请选择角色查看已解包的皮肤。";
            int step = rows.Height / 5, index = 0;
            foreach (var candidate in result.results)
            {
                int y = index++ * step;
                int count = library.Count(candidate.Matches);
                int x = rows.Width*43/100;
                var pick = UiTheme.MakeButton("查看", false, 60, 34);
                pick.Location = new Point(rows.Width - pick.Width, y + (step - pick.Height) / 2);
                int slot = (pick.Left - x) / 3;
                foreach (string data in candidate.images.Take(3))
                {
                    using (var stream = new MemoryStream(Convert.FromBase64String(data)))
                    using (var img = Image.FromStream(stream))
                        rows.Controls.Add(new PictureBox { Image = new Bitmap(img), SizeMode = PictureBoxSizeMode.Zoom,
                            Bounds = new Rectangle(x, y + Px(2), slot - Px(6), step - Px(10)), BackColor = UiTheme.Bg });
                    x += slot;
                }
                int width = rows.Width*40/100;
                rows.Controls.Add(new Label { Text = index + "   " + candidate.name, AutoEllipsis = true,
                    UseMnemonic = false, TextAlign = ContentAlignment.BottomLeft,
                    Bounds = new Rectangle(0, y, width, step/2-Px(2)) });
                rows.Controls.Add(new Label { Text = candidate.count + " 张参考图 · " + (count == 0 ? "未解包" : "库内 " + count + " 项"),
                    ForeColor = UiTheme.Muted, Bounds = new Rectangle(0, y+step/2+Px(2), width, step/2-Px(3)) });
                pick.Enabled = count > 0;
                pick.Click += delegate { Selected = candidate; DialogResult = DialogResult.OK; };
                rows.Controls.Add(pick);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                if (reveal != null) reveal.Dispose();
                Stop();
                DisposeRows();
                if (preview.Image != null) { preview.Image.Dispose(); preview.Image = null; }
            }
            base.Dispose(disposing);
        }
    }
}
