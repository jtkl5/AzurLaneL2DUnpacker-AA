using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    // Keep a snapshot so an open preview never locks an exported PNG.
    internal sealed class PaintingPreview : Form
    {
        readonly MemoryStream bytes;
        readonly Image image;
        readonly string name;
        float zoom = 1;
        PointF offset;
        Point last;

        public PaintingPreview(ModelInfo model, Rectangle area)
        {
            AppBrand.ApplyWindowIcon(this);
            name = string.IsNullOrEmpty(model.DisplayName) ? model.AssetName : model.DisplayName;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(360, 260);
            Size = new Size(Math.Min(980, area.Width), Math.Min(760, area.Height));
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
            BackColor = UiTheme.Header;
            DoubleBuffered = true;
            ResizeRedraw = true;
            bytes = new MemoryStream(File.ReadAllBytes(model.TextureFirstPath), false);
            try
            {
                image = Image.FromStream(bytes, false, true);
                UpdateView();
            }
            catch { Dispose(); throw; }
        }

        float Fit
        {
            get { return Math.Min(1f, Math.Min((float)ClientSize.Width / image.Width,
                                                (float)ClientSize.Height / image.Height)); }
        }

        void UpdateView()
        {
            if (image == null || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            float scale = Fit * zoom;
            float x = Math.Max(0, (image.Width * scale - ClientSize.Width) / 2);
            float y = Math.Max(0, (image.Height * scale - ClientSize.Height) / 2);
            offset.X = Math.Max(-x, Math.Min(x, offset.X));
            offset.Y = Math.Max(-y, Math.Min(y, offset.Y));
            Cursor = x > 0 || y > 0 ? Cursors.Hand : Cursors.Default;
            Text = string.Format("{0}  ·  {1} × {2}  ·  {3:0}%     滚轮缩放   拖动平移   双击复位   Esc 关闭",
                name, image.Width, image.Height, scale * 100);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float scale = Fit * zoom;
            if (scale <= 0) return;
            float w = image.Width * scale, h = image.Height * scale;
            e.Graphics.InterpolationMode = scale < 1 ? InterpolationMode.HighQualityBilinear : InterpolationMode.Bilinear;
            e.Graphics.DrawImage(image, (ClientSize.Width - w) / 2 + offset.X,
                (ClientSize.Height - h) / 2 + offset.Y, w, h);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateView();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Fit <= 0) return;
            float next = Math.Max(1f, Math.Min(Math.Max(8f, 1f / Fit), zoom * (float)Math.Pow(1.2, e.Delta / 120.0)));
            float ratio = next / zoom;
            offset.X = offset.X * ratio + (e.X - ClientSize.Width / 2f) * (1 - ratio);
            offset.Y = offset.Y * ratio + (e.Y - ClientSize.Height / 2f) * (1 - ratio);
            zoom = next;
            UpdateView();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { last = e.Location; Capture = true; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!Capture || e.Button != MouseButtons.Left) return;
            offset.X += e.X - last.X;
            offset.Y += e.Y - last.Y;
            last = e.Location;
            UpdateView();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            zoom = 1;
            UpdateView();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            else base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (image != null) image.Dispose();
                if (bytes != null) bytes.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
