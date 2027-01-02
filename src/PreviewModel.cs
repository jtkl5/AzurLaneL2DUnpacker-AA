using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace AzurLaneL2D
{
    internal abstract class PreviewModel : IDisposable
    {
        public abstract float SelectClip(Clip clip);
        public abstract void Apply(float time);
        public abstract void Dispose();

        public readonly List<Clip> Clips = new List<Clip>();
        public Mesh[] Meshes;
        public Texture[] Textures;
        public int[] Order;
        public PointF Size, Origin;
        public RectangleF TouchFrame = new RectangleF(0, 0, 1, 1);
        internal bool IsolatedFigure;

        internal int PoseRevision { get; set; }
        internal virtual void OverlayExpression(string label) { }
        internal virtual SpineRuleEngine SpineEngine { get { return null; } }
        internal virtual string ActiveSkinName { get { return ""; } }
        internal virtual bool HasSkin(string name) { return false; }
        internal virtual bool SetSkin(string name) { return false; }
        internal virtual bool TryMetaHotspotBounds(string hit, out RectangleF bounds)
        {
            bounds = RectangleF.Empty;
            return false;
        }

        internal virtual bool TryTouchBounds(string drawable, out RectangleF bounds)
        {
            bounds = RectangleF.Empty;
            return false;
        }

        // A positive area distinguishes a precise miss from unavailable geometry.
        internal virtual bool TryTouchContains(string drawable, PointF canvasPoint, out double area)
        {
            area = 0;
            return false;
        }

        internal virtual bool TryTouchAnchor(string drawable, RectangleF viewRect, out PointF anchor)
        {
            anchor = PointF.Empty;
            return false;
        }

        public float Scale;
        public float Opacity = 1;

        internal sealed class Texture
        {
            public int Width, Height;
            // Dimensions of the texture actually uploaded for normal rendering.
            // Ultra may swap in an offline AI rebuild with a different scale,
            // and these let it restore the original without assuming 2x.
            public int OriginalWidth, OriginalHeight;
            public int[] Pixels;
            // Needed by the Ultra texture upscaler: straight-alpha RGB must be
            // read from the original file rather than from the premultiplied
            // render copy. Spine PMA pages are skipped because their file is
            // already premultiplied.
            public string SourcePath;
            public bool SourcePremultiplied;

            public void Upload(int limit)
            {
                if (limit < 1) throw new InvalidOperationException("无法读取显卡贴图上限。");
                while (Width > limit || Height > limit)
                {
                    int w = Math.Max(1, Width / 2), h = Math.Max(1, Height / 2);
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                            Pixels[y * w + x] = Pixels[2 * y * Width + 2 * x];
                    Width = w;
                    Height = h;
                }
                for (int i = 0; i < Width * Height; i++)
                {
                    int argb = Pixels[i];
                    Pixels[i] = (argb & unchecked((int)0xff00ff00)) | ((argb >> 16) & 255) | ((argb & 255) << 16);
                }
            }

            public Texture(string path, bool premultiplied = false)
            {
                SourcePath = path;
                SourcePremultiplied = premultiplied;
                using (var bmp = new Bitmap(path))
                {
                    Width = bmp.Width;
                    Height = bmp.Height;
                    Pixels = new int[checked(Width * Height)];
                    var bits = bmp.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly,
                        premultiplied ? PixelFormat.Format32bppArgb : PixelFormat.Format32bppPArgb);
                    try
                    {
                        for (int y = 0; y < Height; y++)
                            Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), Pixels, y * Width, Width);
                    }
                    finally { bmp.UnlockBits(bits); }
                }
            }
        }

        internal sealed class Mesh
        {
            public int TextureIndex;
            public byte Flags;
            public bool ScreenBlend = false;
            private static readonly int[] EmptyMasks = new int[0];
            public int[] Masks = EmptyMasks;
            public short[] Indices;
            public float[] UV, Points;
            public IntPtr Positions;
            public float Alpha;
            // Invalidated after every Cubism vertex update. Only touch meshes are measured.
            internal bool HitMeasured;
            internal RectangleF HitBounds;
            internal double HitArea;
            public float Red = 1, Green = 1, Blue = 1;
        }

        internal sealed class Clip
        {
            public string Label, Path;
            public override string ToString() { return Label; }
        }
    }
}
