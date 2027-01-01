using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace AzurLaneL2D
{
    // Keep the fan artwork, wording and font data separate from the generic UI.
    // See docs/THIRD_PARTY_NOTICES.md before redistributing or replacing them.
    internal static class LoadingArt
    {
        public const int TickIntervalMs = 125;
        public const int CycleTicks = 16;
        public const string NoticeSummary =
            "方案 B：开源许可仅涵盖项目源码和通用 UI。帕秋莉动画与「少女祈祷中...」为非商用东方 Project 二创，" +
            "原作及角色权利归上海爱丽丝幻乐团（ZUN）所有，遵循东方二次创作指南，加载素材不含商业授权或开源再许可。" +
            "五字点阵来自 BoutiqueBitmap9x9 1.93（© 2020–2022《字言字語》Cen-cyun, Liu / Luke Liu），许可详见第三方声明。";

        private static readonly int[] Frames = { 0, 0, 0, 0, 1, 2, 2, 3, 4, 5, 6, 6, 7, 7, 7, 7 };
        private static readonly Lazy<Bitmap> Patchouli = new Lazy<Bitmap>(
            delegate { return LoadSheet("Loading.Patchouli.png", 256, 32); });
        private static Bitmap LoadSheet(string name, int width, int height)
        {
            using (Stream stream = typeof(LoadingArt).Assembly.GetManifestResourceStream(name))
            {
                if (stream == null) return null;
                try
                {
                    using (Bitmap image = new Bitmap(stream))
                    {
                        if (image.Width != width || image.Height != height) return null;
                        return new Bitmap(image);
                    }
                }
                catch (ArgumentException) { return null; }
            }
        }

        private static int Phase(int tick)
        {
            return (tick % CycleTicks + CycleTicks) % CycleTicks;
        }

        public static int PatchouliFrameForTick(int tick)
        {
            return Frames[Phase(tick)];
        }

        public static void DrawStageBackdrop(Graphics g, Rectangle bounds, bool dark)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            GraphicsState state = g.Save();
            try
            {
                g.SetClip(bounds, CombineMode.Intersect);
                using (Brush fill = new SolidBrush(dark ? PreviewTheme.StageDark : PreviewTheme.StageLight))
                    g.FillRectangle(fill, bounds);
                using (Brush dot = new SolidBrush(dark ? Color.FromArgb(38, 59, 82) : Color.FromArgb(216, 230, 246)))
                {
                    for (int y = bounds.Top + 16; y < bounds.Bottom; y += 32)
                        for (int x = bounds.Left + 16; x < bounds.Right; x += 32)
                            g.FillRectangle(dot, x, y, 2, 2);
                }

                int diameter = Math.Min(384, Math.Min(bounds.Width, bounds.Height) * 4 / 5);
                if (diameter < 2) return;
                Rectangle halo = Center(bounds, diameter, diameter);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Brush fill = new SolidBrush(dark ? Color.FromArgb(32, 50, 71) : Color.FromArgb(247, 251, 255)))
                using (Pen edge = new Pen(dark ? Color.FromArgb(44, 68, 94) : Color.FromArgb(218, 233, 249)))
                {
                    g.FillEllipse(fill, halo);
                    g.DrawEllipse(edge, halo);
                }
            }
            finally { g.Restore(state); }
        }

        private static Rectangle Center(Rectangle area, int width, int height)
        {
            return new Rectangle(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
        }

        private static Rectangle DrawFrame(Graphics g, Rectangle area, Bitmap sheet, Rectangle source, int scale)
        {
            if (sheet == null || area.Width <= 0 || area.Height <= 0) return Rectangle.Empty;
            Rectangle dest = Center(area, source.Width * scale, source.Height * scale);
            GraphicsState state = g.Save();
            try
            {
                g.SetClip(area, CombineMode.Intersect);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                // GDI+ does not guarantee concurrent access to the same image.
                lock (sheet) g.DrawImage(sheet, dest, source, GraphicsUnit.Pixel);
            }
            finally { g.Restore(state); }
            return dest;
        }

        public static Rectangle DrawPatchouli(Graphics g, Rectangle bounds, int tick, int scale)
        {
            if (scale <= 0) scale = Math.Max(2, Math.Min(6, Math.Min(bounds.Width, bounds.Height) / 32));
            Rectangle frame = new Rectangle(PatchouliFrameForTick(tick) * 32, 0, 32, 32);
            return DrawFrame(g, bounds, Patchouli.Value, frame, scale);
        }

        // BoutiqueBitmap9x9 1.93, Cen-cyun Liu. Option B (GLYPHS_BOUTIQUE9).
        private static readonly string[][] Glyphs = {
            new[] { "....#....", "....#....", ".#..#..#.", ".#..#...#", "#...#....", "...##..#.", "......#..", "....##...", ".###....." }, // 少
            new[] { "...#.....", "...#.....", "#########", "..#...#..", ".#....#..", ".###.#...", "....##...", "..##..##.", "##......#" }, // 女
            new[] { "..#....##", "..#..##..", "######...", "...#.####", "..#..#..#", ".##..#..#", "#.##.#..#", "..#.#...#", "..#.#...#" }, // 祈
            new[] { ".#...#...", ".#.######", "###..#...", "..#######", "..#..#.#.", ".########", "##..#..#.", ".#.#.#.#.", ".#....##." }, // 祷
            new[] { "....#....", "#########", "#...#...#", "#...#...#", "#...#...#", "#########", "....#....", "....#....", "....#...." }, // 中
            new[] { "##", "##" }
        };
        private static readonly int[] Offsets = { 0, 11, 22, 33, 44, 55, 59, 63 };

        public static Rectangle GetPrayerTextCenteredBounds(Rectangle bounds, int topY, int scale)
        {
            return Rectangle.Intersect(bounds, new Rectangle(bounds.X + (bounds.Width - 66 * scale) / 2,
                topY, 66 * scale, 12 * scale));
        }

        internal static int PrayerTop(Rectangle area, int scale, int gap, int subH)
        {
            return area.Y + (area.Height - (12 * scale + gap + subH)) / 2;
        }

        internal static void DrawScan(Graphics g, Rectangle area, int tick, int scale, bool dark,
            Font font, string text, int gap, int subH, int pad)
        {
            int top = PrayerTop(area, scale, gap, subH);
            DrawPrayerTextCentered(g, area, top, tick, scale, dark);
            var label = new Rectangle(area.X + pad, top + 12 * scale + gap, Math.Max(1, area.Width - pad * 2), subH);
            if (g.IsVisible(label))
                System.Windows.Forms.TextRenderer.DrawText(g, text, font, label,
                    dark ? Color.FromArgb(176, 198, 224) : Color.FromArgb(120, 140, 164),
                    PreviewTheme.LabelFlags | System.Windows.Forms.TextFormatFlags.HorizontalCenter);
        }

        public static void DrawPrayerTextCentered(Graphics g, Rectangle bounds, int topY, int tick, int scale, bool dark)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0 || scale < 1) return;
            int origin = bounds.X + (bounds.Width - 66 * scale) / 2;
            int phase = Phase(tick);
            GraphicsState state = g.Save();
            try
            {
                g.SetClip(bounds, CombineMode.Intersect);
                g.SmoothingMode = SmoothingMode.None;
                g.PixelOffsetMode = PixelOffsetMode.Default;
                using (Brush shadow = new SolidBrush(dark ? Color.FromArgb(15, 35, 59) : Color.FromArgb(205, 224, 245)))
                using (Brush ink = new SolidBrush(dark ? Color.FromArgb(220, 235, 255) : Color.FromArgb(28, 92, 174)))
                {
                    for (int shift = 1; shift >= 0; shift--)
                    {
                        Brush brush = shift == 1 ? shadow : ink;
                        for (int k = 0; k < Offsets.Length; k++)
                        {
                            string[] rows = Glyphs[Math.Min(k, 5)];
                            int dy = phase / 2 == k ? -2 + phase % 2 : 0;
                            int left = origin + Offsets[k] * scale + shift;
                            int top = topY + (11 - rows.Length + dy) * scale + shift;
                            for (int y = 0; y < rows.Length; y++)
                                for (int x = 0; x < rows[y].Length; x++)
                                    if (rows[y][x] == '#')
                                        g.FillRectangle(brush, left + x * scale, top + y * scale, scale, scale);
                        }
                    }
                }
            }
            finally { g.Restore(state); }
        }
    }
}
