using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    internal static class AppBrand
    {
        private static readonly Lazy<Icon> WindowIcon = new Lazy<Icon>(delegate {
            using (var stream = new MemoryStream(IconBytes(new[] { 16, 20, 24, 32, 40, 48 })))
                return new Icon(stream, SystemInformation.IconSize);
        });

        public static Icon GetWindowIcon() { return WindowIcon.Value; }
        public static void ApplyWindowIcon(Form form) { form.Icon = GetWindowIcon(); }

        public static void DrawGiantAnchor(Graphics g, float cx, float cy, float size, bool darkBg)
        {
            if (size <= 0) return;
            // Supersample even the 16px entry. Punch through this layer only.
            int n = (int)Math.Ceiling(size) * 4;
            using (var layer = new Bitmap(n, n, PixelFormat.Format32bppArgb))
            {
                using (Graphics a = Graphics.FromImage(layer))
                using (var ring = new GraphicsPath())
                using (var bar = PreviewTheme.RoundedRect(new Rectangle(22, 34, 56, 11), 6))
                using (var stem = new GraphicsPath())
                using (var arms = new GraphicsPath())
                using (var flukes = new GraphicsPath())
                using (var width = new Pen(Color.Black, 12))
                using (var halo = new Pen(Color.White, 10.4f) { LineJoin = LineJoin.Round })
                using (var blue = new LinearGradientBrush(new Point(21, 6), new Point(76, 88),
                    Color.FromArgb(72, 190, 255), Color.FromArgb(20, 106, 222)))
                using (var facet = new SolidBrush(Color.FromArgb(45, 10, 52, 132)))
                {
                    a.SmoothingMode = SmoothingMode.AntiAlias;
                    a.ScaleTransform(n / 100f, n / 100f);
                    ring.AddEllipse(36, 6, 28, 28);
                    stem.AddPolygon(new[] { new Point(45, 27), new Point(55, 27), new Point(58, 78),
                        new Point(65, 84), new Point(50, 94), new Point(35, 84), new Point(42, 78) });
                    arms.AddArc(15, 16, 70, 67, 14, 152);
                    arms.Widen(width, null, .08f);
                    flukes.AddPolygon(new[] { new Point(7, 46), new Point(32, 61), new Point(6, 70) });
                    flukes.AddPolygon(new[] { new Point(93, 46), new Point(68, 61), new Point(94, 70) });
                    var parts = new[] { ring, bar, stem, arms, flukes };
                    foreach (var part in parts) a.DrawPath(halo, part);
                    foreach (var part in parts) a.FillPath(blue, part);
                    a.SetClip(new Rectangle(50, 0, 50, 100));
                    using (var shape = new Region(ring))
                    {
                        foreach (var part in parts) shape.Union(part);
                        a.IntersectClip(shape);
                        a.FillRectangle(facet, 50, 0, 50, 100);
                    }
                    a.ResetClip();
                    a.CompositingMode = CompositingMode.SourceCopy;
                    a.FillEllipse(Brushes.Transparent, 43.5f, 13.5f, 13, 13);
                }
                GraphicsState saved = g.Save();
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(layer, new RectangleF(cx - size / 2, cy - size / 2, size, size));
                g.Restore(saved);
            }
        }

        private static byte[] IconEntry(int size)
        {
            using (var image = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                using (var g = Graphics.FromImage(image)) DrawGiantAnchor(g, size / 2f, size / 2f, size, false);
                if (size >= 64) image.Save(stream, ImageFormat.Png);
                else
                {
                    int mask = ((size + 31) / 32) * 4 * size;
                    writer.Write(40); writer.Write(size); writer.Write(size * 2);
                    writer.Write((short)1); writer.Write((short)32);
                    writer.Write(0); writer.Write(4 * size * size);
                    writer.Write(new byte[16]);
                    for (int y = size - 1; y >= 0; y--)
                        for (int x = 0; x < size; x++) writer.Write(image.GetPixel(x, y).ToArgb());
                    writer.Write(new byte[mask]);
                }
                return stream.ToArray();
            }
        }

        private static byte[] IconBytes(int[] sizes)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
                var entries = Array.ConvertAll(sizes, IconEntry);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte side = (byte)(sizes[i] % 256);
                    writer.Write(side); writer.Write(side); writer.Write((short)0);
                    writer.Write((short)1); writer.Write((short)32);
                    writer.Write(entries[i].Length); writer.Write(offset);
                    offset += entries[i].Length;
                }
                foreach (byte[] entry in entries) writer.Write(entry);
                return stream.ToArray();
            }
        }

        internal static byte[] ApplicationIcon()
        {
            return IconBytes(new[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 });
        }
    }

    internal static class PreviewTheme
    {
        public static readonly Color Night = Color.FromArgb(24, 41, 64);
        public static readonly Color NightField = Color.FromArgb(33, 54, 80);
        public static readonly Color NightHover = Color.FromArgb(46, 77, 113);
        public static readonly Color NightEdge = Color.FromArgb(62, 91, 124);
        public static readonly Color WinBg = Color.FromArgb(242, 247, 253);
        public static readonly Color BarBg = Color.White;
        public static readonly Color BarSub = Color.FromArgb(246, 250, 255);
        public static readonly Color StageLight = Color.FromArgb(234, 242, 251);
        public static readonly Color StageDark = Color.FromArgb(28, 43, 61);
        public static readonly Color CaptionBg = Color.FromArgb(244, 249, 255);
        public static readonly Color DrawerBg = Color.FromArgb(247, 250, 254);
        public static readonly Color CardBg = Color.White;
        public static readonly Color CardHover = Color.FromArgb(236, 245, 255);
        public static readonly Color BorderSubtle = Color.FromArgb(209, 224, 240);
        public static readonly Color BorderMid = Color.FromArgb(184, 206, 230);
        public static readonly Color Accent = Color.FromArgb(28, 118, 226);
        public static readonly Color AccentLight = Color.FromArgb(56, 152, 248);
        public static readonly Color AccentSoft = Color.FromArgb(230, 242, 255);
        public static readonly Color AccentBorder = Color.FromArgb(132, 186, 246);
        public static readonly Color Teal = Color.FromArgb(14, 156, 168);
        public static readonly Color Gold = Color.FromArgb(214, 146, 24);
        public static readonly Color GoldBg = Color.FromArgb(255, 248, 230);
        public static readonly Color GoldBd = Color.FromArgb(242, 204, 112);
        public static readonly Color InkPrimary = Color.FromArgb(22, 43, 70);
        public static readonly Color InkSecondary = Color.FromArgb(92, 116, 144);
        public static readonly Color InkMuted = Color.FromArgb(138, 158, 182);
        public static readonly Color Danger = Color.FromArgb(196, 54, 72);
        public static readonly Color DangerBg = Color.FromArgb(254, 240, 242);

        internal const ControlStyles PaintStyles = ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw;
        internal const TextFormatFlags LabelFlags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

        public static float EaseOut(float t)
        {
            t = 1 - Math.Max(0, Math.Min(1, t));
            return 1 - t * t * t;
        }

        public static float SmoothStep(float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        public static Color LerpColor(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static void SmoothFadeMenu(ToolStripDropDown dropDown, int durationMs = 120)
        {
            var timer = new Timer { Interval = 16 };
            var clock = new Stopwatch();
            bool animate = false;
            dropDown.Opening += delegate {
                animate = Application.MessageLoop && SystemInformation.UserInteractive;
                dropDown.Opacity = animate ? 0 : 1;
            };
            dropDown.Opened += delegate { if (animate) { clock.Restart(); timer.Start(); } };
            timer.Tick += delegate {
                float t = (float)clock.Elapsed.TotalMilliseconds / Math.Max(1, durationMs);
                dropDown.Opacity = EaseOut(t);
                if (t >= 1) { timer.Stop(); clock.Reset(); }
            };
            dropDown.Closed += delegate {
                timer.Stop();
                clock.Reset();
                if (!dropDown.IsDisposed) dropDown.Opacity = 1;
            };
            dropDown.Disposed += delegate { timer.Dispose(); };
        }

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr dc, int index);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
        private static readonly int SystemDpi = ReadSystemDpi();
        private static bool missingWindowDpi;

        private static int ReadSystemDpi()
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return 96;
            try { return Math.Max(96, GetDeviceCaps(dc, 88)); } // LOGPIXELSX
            finally { ReleaseDC(IntPtr.Zero, dc); }
        }

        public static int Dpi(Control c)
        {
            if (c != null)
            {
                int dpi = c.DeviceDpi;
                if (dpi > 96) return dpi;
                if (!missingWindowDpi && c.IsHandleCreated)
                {
                    try
                    {
                        dpi = (int)GetDpiForWindow(c.Handle);
                        if (dpi >= 96) return dpi;
                    }
                    catch (EntryPointNotFoundException) { missingWindowDpi = true; }
                }
            }
            return SystemDpi;
        }

        public static int Px(Control c, int dip)
        {
            return (int)Math.Round(dip * Dpi(c) / 96f);
        }

        internal static Padding Insets(Control control, int left, int top, int right, int bottom)
        {
            return new Padding(Px(control, left), Px(control, top), Px(control, right), Px(control, bottom));
        }

        internal static int TextWidth(Control control, string text)
        {
            return TextRenderer.MeasureText(text, control.Font, Size.Empty,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        }

        internal static int ComboWidth(ComboBox combo, int minDip)
        {
            int width = Px(combo, minDip);
            foreach (object item in combo.Items)
                width = Math.Max(width, TextWidth(combo, combo.GetItemText(item)) + Px(combo, 36));
            return width;
        }

        public static GraphicsPath RoundedRect(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int side = Math.Min(rect.Width, rect.Height);
            if (side <= 0) return path;
            if (radius <= 0 || side < 2)
            {
                path.AddRectangle(rect);
                return path;
            }
            int d = Math.Min(side, 2 * Math.Min(radius, side));
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void Box(Graphics g, Rectangle area, int radius, Color fill, Color edge, int stroke)
        {
            if (area.Width <= stroke || area.Height <= stroke) return;
            area.X += stroke / 2;
            area.Y += stroke / 2;
            area.Width -= stroke;
            area.Height -= stroke;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = RoundedRect(area, radius))
            {
                using (Brush brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (stroke > 0)
                    using (Pen pen = new Pen(edge, stroke)) g.DrawPath(pen, path);
            }
            g.SmoothingMode = old;
        }

        // All symbols use the same 20-unit square, centered without stretching.
        private static void Icon(Graphics g, Rectangle r, Color color, Action<Graphics, Pen, Brush> paint)
        {
            float size = Math.Min(r.Width, r.Height);
            if (size <= 0) return;
            GraphicsState saved = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(r.X + (r.Width - size) / 2, r.Y + (r.Height - size) / 2);
                g.ScaleTransform(size / 20, size / 20);
                using (Pen pen = new Pen(color, 2))
                using (Brush brush = new SolidBrush(color))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    paint(g, pen, brush);
                }
            }
            finally { g.Restore(saved); }
        }

        public static void DrawPlay(Graphics g, Rectangle r, Color color)
        {
            DrawTriangle(g, r, color, ArrowDirection.Right);
        }

        public static void DrawPause(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                a.FillRectangle(b, 4, 3, 4, 14);
                a.FillRectangle(b, 12, 3, 4, 14);
            });
        }

        public static void DrawReplay(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                a.DrawArc(p, 3, 3, 14, 14, 153, -294);
                a.FillPolygon(b, new[] { new Point(2, 2), new Point(2, 9), new Point(9, 9) });
            });
        }

        public static void DrawSwitch(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                a.DrawLines(p, new[] { new Point(2, 7), new Point(17, 7), new Point(13, 3) });
                a.DrawLines(p, new[] { new Point(18, 13), new Point(3, 13), new Point(7, 17) });
            });
        }

        public static void DrawList(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                for (int y = 4; y <= 16; y += 6)
                {
                    a.FillEllipse(b, 1.5f, y - 1.5f, 3, 3);
                    a.DrawLine(p, 8, y, 18, y);
                }
            });
        }

        public static void DrawFullscreen(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        int x = 10 + sx * 7, y = 10 + sy * 7;
                        a.DrawLine(p, x, y, x - sx * 5, y);
                        a.DrawLine(p, x, y, x, y - sy * 5);
                    }
            });
        }

        public static void DrawTriangle(Graphics g, Rectangle r, Color color, ArrowDirection direction)
        {
            Icon(g, r, color, (a, p, b) => {
                a.TranslateTransform(10, 10);
                a.RotateTransform(direction == ArrowDirection.Up ? -90 : direction == ArrowDirection.Down ? 90 :
                    direction == ArrowDirection.Left ? 180 : 0);
                a.FillPolygon(b, new[] { new Point(-5, -7), new Point(7, 0), new Point(-5, 7) });
            });
        }

        public static void DrawSpark(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => a.FillPolygon(b, new[] {
                new Point(10, 1), new Point(13, 7), new Point(19, 10), new Point(13, 13),
                new Point(10, 19), new Point(7, 13), new Point(1, 10), new Point(7, 7) }));
        }

        public static void DrawContrast(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                a.FillPie(b, 2, 2, 16, 16, 90, 180);
                a.DrawEllipse(p, 2, 2, 16, 16);
            });
        }

        public static void DrawDots(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                for (int x = 2; x <= 14; x += 6) a.FillEllipse(b, x, 8, 4, 4);
            });
        }

        public static void DrawClose(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                a.DrawLine(p, 4, 4, 16, 16);
                a.DrawLine(p, 4, 16, 16, 4);
            });
        }

        public static void DrawNote(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                a.FillEllipse(b, 3, 12, 8, 6);
                a.DrawLine(p, 10, 15, 10, 3);
                a.DrawBezier(p, 10, 3, 12, 7, 16, 4, 16, 10);
            });
        }

        public static void DrawRing(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                a.DrawEllipse(p, 4, 6, 12, 12);
                a.FillPolygon(b, new[] { new Point(5, 3), new Point(8, 1), new Point(12, 1),
                    new Point(15, 3), new Point(10, 8) });
            });
        }

        public static void DrawDrawerIcon(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                a.DrawRectangle(p, 2, 3, 16, 14);
                a.FillRectangle(b, 12, 3, 6, 14);
            });
        }

        public static void DrawPlus(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => {
                a.DrawLine(p, 3, 10, 17, 10);
                a.DrawLine(p, 10, 3, 10, 17);
            });
        }

        public static void DrawMinus(Graphics g, Rectangle r, Color color)
        {
            Icon(g, r, color, (a, p, b) => a.DrawLine(p, 3, 10, 17, 10));
        }
    }

    internal sealed class LightMenuRenderer : ToolStripProfessionalRenderer
    {
        public bool Dark { get; set; }
        public LightMenuRenderer() { RoundedEdges = true; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (Brush brush = new SolidBrush(Dark ? PreviewTheme.Night : PreviewTheme.BarBg))
                e.Graphics.FillRectangle(brush, e.ToolStrip.ClientRectangle);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            Rectangle r = e.ToolStrip.ClientRectangle;
            if (r.Width < 2 || r.Height < 2) return;
            int radius = PreviewTheme.Px(e.ToolStrip, 7);
            if (e.ToolStrip is ToolStripDropDown &&
                (e.ToolStrip.Region == null || !e.ToolStrip.Region.GetBounds(e.Graphics).Equals((RectangleF)r)))
            {
                Region oldRegion = e.ToolStrip.Region;
                using (GraphicsPath outline = PreviewTheme.RoundedRect(r, radius))
                    e.ToolStrip.Region = new Region(outline);
                if (oldRegion != null) oldRegion.Dispose();
            }
            r.Width--;
            r.Height--;
            using (GraphicsPath path = PreviewTheme.RoundedRect(r, radius))
            using (Pen pen = new Pen(Dark ? PreviewTheme.NightEdge : PreviewTheme.BorderSubtle))
                e.Graphics.DrawPath(pen, path);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled || !(e.Item.Selected || e.Item.Pressed)) return;
            Rectangle r = new Rectangle(Point.Empty, e.Item.Size);
            r.Inflate(-PreviewTheme.Px(e.ToolStrip, 2), -1);
            PreviewTheme.Box(e.Graphics, r, PreviewTheme.Px(e.ToolStrip, 5), Dark ? PreviewTheme.NightHover : PreviewTheme.AccentSoft, Color.Empty, 0);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = e.ImageRectangle;
            SmoothingMode old = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(PreviewTheme.Accent, PreviewTheme.Px(e.ToolStrip, 2)))
                e.Graphics.DrawLines(pen, new[] { new Point(r.X + r.Width / 8, r.Y + r.Height / 2),
                    new Point(r.X + r.Width * 2 / 5, r.Y + r.Height * 4 / 5),
                    new Point(r.X + r.Width * 7 / 8, r.Y + r.Height / 5) });
            e.Graphics.SmoothingMode = old;
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int pad = PreviewTheme.Px(e.ToolStrip, 6);
            int y = e.Item.Height / 2;
            using (Pen pen = new Pen(Dark ? PreviewTheme.NightEdge : PreviewTheme.BorderSubtle))
                e.Graphics.DrawLine(pen, pad, y, e.Item.Width - pad, y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            bool shortcut = (e.TextFormat & TextFormatFlags.Right) != 0;
            e.TextColor = !e.Item.Enabled ? PreviewTheme.InkMuted :
                Dark ? (shortcut ? Color.LightSteelBlue : Color.AliceBlue) :
                shortcut ? PreviewTheme.InkSecondary : PreviewTheme.InkPrimary;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            PreviewTheme.DrawTriangle(e.Graphics, e.ArrowRectangle, PreviewTheme.Accent, e.Direction);
        }
    }

    // Interruptible hover and selection/press channels share one UI timer.
    internal sealed class StateTransition
    {
        private readonly Control owner;
        private readonly Timer timer = new Timer { Interval = 16 };
        private readonly Stopwatch clock = new Stopwatch();
        private float fromHot, fromActive, toHot, toActive;
        internal float Hot { get; private set; }
        internal float Active { get; private set; }

        internal event Action Changed;
        private readonly int duration;
        internal StateTransition(Control control, int milliseconds = 140)
        {
            owner = control;
            duration = milliseconds;
            timer.Tick += delegate { Update((float)clock.Elapsed.TotalMilliseconds / duration); };
            control.VisibleChanged += delegate { if (!owner.Visible) Update(1); };
            control.HandleDestroyed += delegate { Update(1); };
            control.Disposed += delegate { timer.Dispose(); };
        }

        internal void Set(bool hot, bool active)
        {
            float h = hot ? 1 : 0, a = active ? 1 : 0;
            if (h == toHot && a == toActive) return;
            fromHot = Hot;
            fromActive = Active;
            toHot = h;
            toActive = a;
            if (!owner.Visible || !owner.IsHandleCreated || !Application.MessageLoop || !SystemInformation.UserInteractive) { Update(1); return; }
            clock.Restart();
            timer.Start();
        }

        private void Update(float t)
        {
            float f = PreviewTheme.EaseOut(t);
            Hot = fromHot + (toHot - fromHot) * f;
            Active = fromActive + (toActive - fromActive) * f;
            if (t >= 1) { timer.Stop(); clock.Reset(); }
            if (!owner.IsDisposed && !owner.Disposing)
            {
                if (Changed != null) Changed();
                if (owner.IsHandleCreated && owner.Visible) owner.Invalidate();
            }
        }
    }

    internal sealed class LoadingFadeCover : Form
    {
        private readonly Control target;
        private readonly Form host;
        private readonly Timer timer = new Timer { Interval = 16 };
        private readonly Stopwatch clock = new Stopwatch();
        private readonly Bitmap snapshot;
        private int duration;
        private bool incoming;

        protected override bool ShowWithoutActivation { get { return true; } }

        // At exactly 1.0 WinForms normally removes WS_EX_LAYERED. Keep the
        // fully opaque first frame click-through even during texture upload.
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetLayeredWindowAttributes(Handle, 0, (byte)Math.Round(255 * Opacity), 2);
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x20 | 0x80 | 0x80000; return cp; }
        }

        private LoadingFadeCover(Control area, Form owner, Bitmap image)
        {
            target = area;
            host = owner;
            snapshot = image;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            Opacity = 1;
            Bounds = area.RectangleToScreen(area.ClientRectangle);
            host.LocationChanged += SyncPosition;
            host.SizeChanged += End;
            host.FormClosing += End;
            target.Disposed += End;
            target.VisibleChanged += VisibilityChanged;
            if (area != host)
            {
                target.SizeChanged += End;
                target.LocationChanged += SyncPosition;
            }
            timer.Tick += delegate {
                float p = (float)clock.Elapsed.TotalMilliseconds / duration;
                if (incoming)
                {
                    Opacity = PreviewTheme.SmoothStep(p);
                    if (p >= 1) { timer.Stop(); clock.Reset(); }
                }
                else if (p >= 1) Dispose();
                else Opacity = 1 - PreviewTheme.SmoothStep(p);
            };
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.DrawImageUnscaled(snapshot, 0, 0);
        }

        internal static LoadingFadeCover Freeze(Control area, Func<Bitmap> capture, bool incoming = false)
        {
            var owner = area.TopLevelControl as Form;
            if (!Application.MessageLoop || !SystemInformation.UserInteractive || !area.Visible || !area.IsHandleCreated || owner == null || !owner.Visible ||
                owner.WindowState == FormWindowState.Minimized || area.Width < 1 || area.Height < 1) return null;
            Bitmap image = null;
            LoadingFadeCover cover = null;
            try
            {
                image = capture();
                if (image == null) return null;
                cover = new LoadingFadeCover(area, owner, image);
                if (incoming) { cover.incoming = true; cover.Opacity = 0; }
                cover.Show(owner);
                if (incoming) cover.Fade(160);
                cover.Update();
                return cover;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                if (cover != null) cover.Dispose();
                else if (image != null) image.Dispose();
                return null;
            }
        }

        internal static LoadingFadeCover FreezeControl(Control area)
        {
            return Freeze(area, delegate {
                var image = new Bitmap(area.ClientSize.Width, area.ClientSize.Height);
                try { area.DrawToBitmap(image, area.ClientRectangle); return image; }
                catch { image.Dispose(); throw; }
            });
        }

        private void SyncPosition(object sender, EventArgs e)
        {
            if (host.WindowState == FormWindowState.Minimized) Dispose();
            else Location = target.PointToScreen(Point.Empty);
        }

        private void VisibilityChanged(object sender, EventArgs e) { if (!target.Visible) Dispose(); }
        private void End(object sender, EventArgs e) { Dispose(); }

        internal void Fade(int milliseconds)
        {
            if (IsDisposed) return;
            duration = Math.Max(1, milliseconds);
            clock.Restart();
            timer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed && !Disposing)
            {
                timer.Dispose();
                host.LocationChanged -= SyncPosition;
                host.SizeChanged -= End;
                host.FormClosing -= End;
                target.Disposed -= End;
                target.VisibleChanged -= VisibilityChanged;
                target.SizeChanged -= End;
                target.LocationChanged -= SyncPosition;
                snapshot.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class TogglePill : CheckBox
    {
        private bool hover;

        private readonly StateTransition transition;
        public TogglePill()
        {
            transition = new StateTransition(this);
            CheckedChanged += delegate { transition.Set(hover, Checked); };
            SetStyle(PreviewTheme.PaintStyles, true);
            AutoSize = false;
            Size = new Size(PreviewTheme.Px(this, 76), PreviewTheme.Px(this, 30));
            BackColor = PreviewTheme.BarSub;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; transition.Set(hover, Checked); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; transition.Set(hover, Checked); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            float h = transition.Hot, a = transition.Active;
            Color fill = !Enabled ? PreviewTheme.WinBg : PreviewTheme.LerpColor(
                PreviewTheme.LerpColor(PreviewTheme.CardBg, PreviewTheme.CardHover, h),
                PreviewTheme.LerpColor(PreviewTheme.Accent, PreviewTheme.AccentLight, h), a);
            Color border = !Enabled ? PreviewTheme.BorderSubtle : PreviewTheme.LerpColor(
                PreviewTheme.LerpColor(PreviewTheme.BorderMid, PreviewTheme.Accent, a), PreviewTheme.AccentLight, h);
            Color ink = !Enabled ? PreviewTheme.InkMuted : PreviewTheme.LerpColor(PreviewTheme.InkSecondary, Color.White, a);
            PreviewTheme.Box(g, ClientRectangle, Height / 2, fill, border, PreviewTheme.Px(this, 1));
            int dot = PreviewTheme.Px(this, 7), gap = PreviewTheme.Px(this, 5);
            using (Font bold = Checked ? new Font(Font, FontStyle.Bold) : null)
            {
                Font label = bold ?? Font;
                int width = TextRenderer.MeasureText(g, Text, label, new Size(int.MaxValue, int.MaxValue), PreviewTheme.LabelFlags).Width;
                int x = Math.Max(gap, (Width - width - gap - dot) / 2);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Brush brush = new SolidBrush(ink))
                    g.FillEllipse(brush, x, (Height - dot) / 2f, dot, dot);
                x += dot + gap;
                if (Width > x + gap)
                    TextRenderer.DrawText(g, Text, label, new Rectangle(x, 0, Width - x - gap, Height),
                        ink, PreviewTheme.LabelFlags);
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -gap, -gap), ink, fill);
        }
    }

    internal sealed class DrawerToggleButton : Button
    {
        private bool open;
        private bool hover;

        private readonly StateTransition transition;
        public DrawerToggleButton()
        {
            transition = new StateTransition(this);
            FlatStyle = FlatStyle.Flat;
            SetStyle(PreviewTheme.PaintStyles, true);
            BackColor = PreviewTheme.BarBg;
            Size = new Size(PreviewTheme.Px(this, 144), PreviewTheme.Px(this, 34));
            Cursor = Cursors.Hand;
        }

        public bool DrawerOpen
        {
            get { return open; }
            set { if (open != value) { open = value; transition.Set(hover, open); } }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; transition.Set(hover, open); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; transition.Set(hover, open); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            bool compact = Text == "互动";
            int gap = PreviewTheme.Px(this, compact ? 4 : 6), size = PreviewTheme.Px(this, compact ? 16 : 18);
            int arrow = PreviewTheme.Px(this, compact ? 10 : 12);
            Color ink = Enabled ? PreviewTheme.Accent : PreviewTheme.InkMuted;
            float a = transition.Active;
            Color edge = !Enabled ? PreviewTheme.BorderSubtle :
                PreviewTheme.LerpColor(PreviewTheme.AccentBorder, ink, Math.Max(a, transition.Hot));
            Color fill = PreviewTheme.LerpColor(PreviewTheme.CardBg, PreviewTheme.AccentSoft, transition.Hot);
            PreviewTheme.Box(g, ClientRectangle, PreviewTheme.Px(this, 8),
                Enabled ? PreviewTheme.LerpColor(fill, Color.FromArgb(213, 234, 255), a) : PreviewTheme.WinBg,
                edge, Enabled && a > .5f ? PreviewTheme.Px(this, 2) : 1);
            PreviewTheme.DrawDrawerIcon(g, new Rectangle(gap, (Height - size) / 2, size, size), ink);
            PreviewTheme.DrawTriangle(g, new Rectangle(Width - gap - arrow, (Height - arrow) / 2, arrow, arrow),
                ink, open ? ArrowDirection.Right : ArrowDirection.Left);
            int x = size + gap + gap / 2;
            int width = Width - x - arrow - gap - gap / 2;
            if (width > 0)
                TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, width, Height),
                    ink, PreviewTheme.LabelFlags | TextFormatFlags.HorizontalCenter);
            if (Enabled && a > 0)
            {
                int bar = PreviewTheme.Px(this, 4);
                using (Brush b = new SolidBrush(Color.FromArgb((int)(a * 255), ink))) g.FillRectangle(b, Width / 4, Height - bar, Width / 2, bar);
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -gap, -gap));
        }
    }

    internal sealed class LightSeekBar : Control
    {
        private int minimum, maximum = 10000, current, pointer;
        private double totalSeconds;
        private bool hover;
        public event EventHandler Scroll;
        public bool Dragging { get; private set; }

        private readonly StateTransition transition;
        private float hoverT { get { return transition.Hot; } }

        public LightSeekBar()
        {
            transition = new StateTransition(this);
            MouseEnter += delegate { hover = true; transition.Set(true, false); };
            SetStyle(PreviewTheme.PaintStyles | ControlStyles.Selectable, true);
            Size = new Size(Px(200), Px(48));
            BackColor = PreviewTheme.BarBg;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Slider;
            TabStop = true;
        }

        public int Minimum
        {
            get { return minimum; }
            set
            {
                minimum = value;
                maximum = Math.Max(minimum, maximum);
                Value = current;
                Invalidate();
            }
        }

        public int Maximum
        {
            get { return maximum; }
            set
            {
                maximum = value;
                minimum = Math.Min(minimum, maximum);
                Value = current;
                Invalidate();
            }
        }

        public int Value
        {
            get { return current; }
            set
            {
                int next = Math.Max(minimum, Math.Min(maximum, value));
                if (current == next) return;
                current = next;
                Invalidate();
            }
        }

        public double TotalSeconds
        {
            get { return totalSeconds; }
            set
            {
                totalSeconds = double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Max(0, value);
                if (hover || Dragging) Invalidate();
            }
        }

        private int Px(int dip) { return PreviewTheme.Px(this, dip); }
        private int Inset { get { return Math.Min(Width / 2, Px(12)); } }
        private int Span { get { return Math.Max(1, Width - 2 * Inset); } }

        private double Fraction(int x)
        {
            return Math.Max(0, Math.Min(1, (x - Inset) / (double)Span));
        }

        private void Seek(int next)
        {
            Value = next;
            EventHandler handler = Scroll;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void MovePointer(int x)
        {
            transition.Set(hover || Dragging, false);
            pointer = x;
            if (Dragging) Seek((int)Math.Round(minimum + ((double)maximum - minimum) * Fraction(x)));
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            // Do not let a secondary button-up release WinForms capture mid-seek.
            if (Dragging && ((m.Msg >= 0x204 && m.Msg <= 0x209) || (m.Msg >= 0x20B && m.Msg <= 0x20D)))
            {
                m.Result = m.Msg >= 0x20B ? (IntPtr)1 : IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Enabled && e.Button == MouseButtons.Left)
            {
                Focus();
                Capture = true;
                Dragging = true;
            }
            base.OnMouseDown(e);
            if (Dragging && e.Button == MouseButtons.Left) MovePointer(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            hover = ClientRectangle.Contains(e.Location);
            MovePointer(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            transition.Set(Dragging, false);
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (Dragging && e.Button == MouseButtons.Left)
            {
                MovePointer(e.X);
                Dragging = false;
                hover = ClientRectangle.Contains(e.Location);
                Capture = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) { Dragging = false; transition.Set(hover, false); Invalidate(); }
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            if (!Enabled) { Dragging = hover = false; Capture = false; transition.Set(false, false); }
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Home || key == Keys.End ||
                base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || Dragging) return;
            int step = Math.Max(1, (int)(((double)maximum - minimum) / 100));
            switch (e.KeyCode)
            {
                case Keys.Home: Seek(minimum); break;
                case Keys.End: Seek(maximum); break;
                case Keys.Left: Seek((int)Math.Max(minimum, (long)current - step)); break;
                case Keys.Right: Seek((int)Math.Min(maximum, (long)current + step)); break;
                default: return;
            }
            e.Handled = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 2 || Height < 2) return;
            Graphics g = e.Graphics;
            int left = Inset, width = Span, y = Math.Min(Height - Px(12), Height / 2 + Px(5));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (!Enabled)
            {
                using (Pen pen = new Pen(PreviewTheme.BorderMid, Px(2)))
                {
                    pen.DashStyle = DashStyle.Dash;
                    g.DrawLine(pen, left, y, left + width, y);
                }
                return;
            }

            float t = hoverT;
            float h = Px(5) + t * (Px(6) - Px(5));
            float radius = Px(6) + t * (Px(7) - Px(6));
            int played = (int)Math.Round(width * ((double)current - minimum) / Math.Max(1, (double)maximum - minimum));
            int x = left + played;
            using (var track = new Pen(Color.FromArgb(216, 230, 246), h))
            {
                track.StartCap = track.EndCap = LineCap.Round;
                g.DrawLine(track, left, y, left + width, y);
                track.Color = PreviewTheme.AccentLight;
                if (played > 0) g.DrawLine(track, left, y, x, y);
            }
            if (t > 0)
            {
                int halo = Px(11);
                using (Brush glow = new SolidBrush(Color.FromArgb((int)(255 * t), 214, 234, 255)))
                    g.FillEllipse(glow, x - halo, y - halo, halo * 2, halo * 2);
                DrawTime(g, y - halo);
            }
            using (Pen pen = new Pen(PreviewTheme.Accent, Px(2)))
            {
                g.FillEllipse(Brushes.White, x - radius, y - radius, radius * 2, radius * 2);
                g.DrawEllipse(pen, x - radius, y - radius, radius * 2, radius * 2);
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, new Rectangle(1, y - Px(11), Width - 2, Px(22)));
        }

        private void DrawTime(Graphics g, int available)
        {
            string time = (Fraction(pointer) * totalSeconds).ToString("0.0") + "s";
            Size size = TextRenderer.MeasureText(g, time, Font, new Size(int.MaxValue, int.MaxValue), PreviewTheme.LabelFlags);
            int w = Math.Min(Width, size.Width + Px(14));
            int h = Math.Min(available, Math.Max(Px(20), size.Height + Px(2)));
            if (h < 1 || w < 1) return;
            int x = Math.Max(0, Math.Min(Width - w, pointer - w / 2));
            Rectangle bubble = new Rectangle(x, (available - h) / 2 + (int)Math.Round(Px(4) * (1 - hoverT)), w, h);
            int alpha = (int)(255 * hoverT);
            PreviewTheme.Box(g, bubble, Px(7), Color.FromArgb(alpha, PreviewTheme.Accent), Color.Empty, 0);
            using (Brush ink = new SolidBrush(Color.FromArgb(alpha, Color.White)))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(time, Font, ink, bubble, format);
        }
    }

    internal sealed class SearchField : Panel
    {
        private readonly TextBox input;
        private readonly bool search;
        private readonly StateTransition transition;
        private bool dark;

        internal SearchField(TextBox box, bool showSearch)
        {
            SetStyle(PreviewTheme.PaintStyles, true);
            transition = new StateTransition(this);
            input = box;
            search = showSearch;
            input.BorderStyle = BorderStyle.None;
            input.Dock = DockStyle.None;
            input.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            input.Margin = Padding.Empty;
            Controls.Add(input);
            Dark = false;
            input.Enter += delegate { transition.Set(false, true); };
            input.Leave += delegate { transition.Set(false, false); };
            input.MouseEnter += delegate { transition.Set(true, input.Focused); };
            input.MouseLeave += delegate { transition.Set(false, input.Focused); };
            Click += delegate { input.Focus(); };
            Resize += delegate { PositionInput(); };
            input.FontChanged += delegate { PositionInput(); };
            PositionInput();
        }

        private void PositionInput()
        {
            int left = PreviewTheme.Px(this, search ? 32 : 9);
            input.SetBounds(left, Math.Max(1, (Height - input.PreferredHeight) / 2),
                Math.Max(1, Width - left - PreviewTheme.Px(this, 9)), input.PreferredHeight);
        }

        internal bool Dark
        {
            get { return dark; }
            set
            {
                dark = value;
                BackColor = input.BackColor = dark ? PreviewTheme.NightField : Color.White;
                input.ForeColor = dark ? Color.AliceBlue : PreviewTheme.InkPrimary;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent == null ? BackColor : Parent.BackColor);
            Color edge = PreviewTheme.LerpColor(dark ? PreviewTheme.NightEdge : PreviewTheme.BorderMid,
                dark ? PreviewTheme.AccentLight : PreviewTheme.Accent, Math.Max(transition.Active, transition.Hot * .55f));
            PreviewTheme.Box(g, ClientRectangle, PreviewTheme.Px(this, 7), BackColor, edge, PreviewTheme.Px(this, 1));
            if (!search) return;
            float u = PreviewTheme.Dpi(this) / 96f, y = Height / 2f;
            using (var pen = new Pen(dark ? Color.LightSteelBlue : PreviewTheme.InkSecondary, 1.6f * u))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawEllipse(pen, 10 * u, y - 6 * u, 10 * u, 10 * u);
                g.DrawLine(pen, 19 * u, y + 3 * u, 23 * u, y + 7 * u);
            }
        }
    }

    internal sealed class LightComboBox : ComboBox
    {
        private readonly StateTransition transition;

        private bool dark;
        public bool Dark
        {
            get { return dark; }
            set
            {
                dark = value;
                BackColor = dark ? PreviewTheme.NightField : Color.White;
                ForeColor = dark ? Color.AliceBlue : PreviewTheme.InkPrimary;
                Invalidate();
            }
        }

        public LightComboBox()
        {
            transition = new StateTransition(this);
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            SetStyle(PreviewTheme.PaintStyles, true);
            Dark = false;
            UpdateHeight();
        }

        private void UpdateHeight()
        {
            ItemHeight = Math.Max(Font.Height + PreviewTheme.Px(this, 4), PreviewTheme.Px(this, 30) - 6);
        }

        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); UpdateHeight(); }
        protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); UpdateHeight(); }
        protected override void OnMouseEnter(EventArgs e) { transition.Set(true, Focused); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { transition.Set(false, Focused); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); transition.Set(false, true); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); transition.Set(false, false); }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent == null ? PreviewTheme.BarBg : Parent.BackColor);
            Color edge = PreviewTheme.LerpColor(Dark ? PreviewTheme.NightEdge : PreviewTheme.BorderMid,
                Dark ? PreviewTheme.AccentLight : PreviewTheme.Accent, Enabled ? Math.Max(transition.Hot * .6f, transition.Active) : 0);
            Color fill = PreviewTheme.LerpColor(BackColor, Dark ? PreviewTheme.NightHover : PreviewTheme.CaptionBg, transition.Hot);
            PreviewTheme.Box(g, ClientRectangle, PreviewTheme.Px(this, 7), fill, edge, PreviewTheme.Px(this, 1));
            int pad = PreviewTheme.Px(this, 8), arrow = PreviewTheme.Px(this, 10);
            Color ink = Enabled ? ForeColor : PreviewTheme.InkMuted;
            if (Width > pad * 3 + arrow)
                TextRenderer.DrawText(g, Text, Font, new Rectangle(pad, 0, Width - pad * 3 - arrow, Height),
                    ink, PreviewTheme.LabelFlags);
            int x = Width - pad - arrow, y = Height / 2 - arrow / 4;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(Enabled ? PreviewTheme.Accent : PreviewTheme.InkMuted, PreviewTheme.Px(this, 2)))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] { new Point(x, y), new Point(x + arrow / 2, y + arrow / 2),
                    new Point(x + arrow, y) });
            }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (Brush fill = new SolidBrush(selected ? (Dark ? PreviewTheme.NightHover : PreviewTheme.AccentSoft) : BackColor))
                e.Graphics.FillRectangle(fill, e.Bounds);
            if (e.Index >= 0 && e.Index < Items.Count)
            {
                Rectangle text = Rectangle.Inflate(e.Bounds, -PreviewTheme.Px(this, 6), 0);
                TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, text,
                    Enabled ? ForeColor : PreviewTheme.InkMuted, PreviewTheme.LabelFlags);
            }
            base.OnDrawItem(e);
        }
    }
}
