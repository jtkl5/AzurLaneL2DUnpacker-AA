using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace AzurLaneL2D
{
    internal sealed partial class ModelSurface
    {
        // The first frame always uses the original textures. Only PNG decode runs
        // in the background. All GL work stays on the owning UI thread.
        internal bool UseAiTextures;
        internal int AtlasLimit { get { return textureUpscaleLimit; } }
        private int textureUpscaleLimit, textureUpscaleState, nextAtlas; // 0 pending, 1 ready, 2 unavailable
        private float[] textureScales;
        private uint[] originals;
        private TextureFilter upscaleWorker;
        private readonly SortedDictionary<int, int> aiCounts = new SortedDictionary<int, int>();
        private int builtInCount;
        private Queue<KeyValuePair<int, string>> candidates;
        private AtlasUpload upload;
        private System.Windows.Forms.Timer upscaleTimer;
        internal Action<string> TextureNotice;

        private string TextureUpscaleMessage
        {
            get
            {
                var sources = new List<string>();
                int remaining = textures.Length - builtInCount;
                foreach (var pair in aiCounts)
                {
                    sources.Add("AI " + pair.Key + "× " + pair.Value + " 张");
                    remaining -= pair.Value;
                }
                if (builtInCount > 0) sources.Add("内置 2× " + builtInCount + " 张");
                if (remaining > 0) sources.Add("原图 " + remaining + " 张");
                return "增强贴图：" + string.Join(" + ", sources);
            }
        }

        private void StartUpscale()
        {
            if (upscaleTimer != null || textureUpscaleState != 0 || filter == null) return;
            upscaleTimer = new System.Windows.Forms.Timer { Interval = 15 };
            upscaleTimer.Tick += delegate {
                if (!ready || Quality != PictureQuality.Ultra) { StopUpscale(); return; }
                if (wglGetCurrentContext() != context && !wglMakeCurrent(dc, context)) return;
                AdvanceUpscale();
            };
            upscaleTimer.Start();
        }

        private void StopUpscale()
        {
            if (upscaleTimer != null) { upscaleTimer.Dispose(); upscaleTimer = null; }
            if (upload != null)
            {
                // Context destruction releases GPU resources itself. Never delete
                // an ID in another view's context during a paired skin change.
                if (ready && wglGetCurrentContext() == context) upscaleWorker.ReleaseTexture(upload.Id);
                upload.Cancel();
                upload = null;
            }
            candidates = null;
            nextAtlas = 0;
        }

        internal void RestoreOriginalTextures()
        {
            if (!ready || (wglGetCurrentContext() != context && !wglMakeCurrent(dc, context))) return;
            StopUpscale();
            // Keep original IDs until the swap back, including partial upgrades.
            // This also restores the exact original wrap and mipmap settings.
            if (originals != null)
            {
                for (int i = 0; i < originals.Length; i++)
                {
                    if (originals[i] == 0) continue;
                    upscaleWorker.ReleaseTexture(textures[i]);
                    textures[i] = originals[i];
                    textureScales[i] = 1f;
                    model.Textures[i].Width = model.Textures[i].OriginalWidth;
                    model.Textures[i].Height = model.Textures[i].OriginalHeight;
                }
                originals = null;
            }
            textureUpscaleState = builtInCount = 0;
            aiCounts.Clear();
        }

        private Queue<KeyValuePair<int, string>> Sources(PreviewModel.Texture image)
        {
            var list = new List<KeyValuePair<int, string>>();
            if (!image.SourcePremultiplied && !string.IsNullOrEmpty(image.SourcePath) &&
                image.Width <= textureUpscaleLimit / 2 && image.Height <= textureUpscaleLimit / 2)
            {
                try
                {
                    string parent = Path.GetDirectoryName(Path.GetDirectoryName(image.SourcePath));
                    string ai = Path.Combine(parent, "textures_ai");
                    if (UseAiTextures && Directory.Exists(ai))
                        foreach (string dir in Directory.GetDirectories(ai))
                        {
                            string name = Path.GetFileName(dir);
                            int scale;
                            if (!name.EndsWith("x", StringComparison.Ordinal) ||
                                !int.TryParse(name.Substring(0, name.Length - 1), out scale) || scale < 2 ||
                                image.Width > textureUpscaleLimit / scale || image.Height > textureUpscaleLimit / scale) continue;
                            string path = Path.Combine(dir, Path.GetFileName(image.SourcePath));
                            if (File.Exists(path)) list.Add(new KeyValuePair<int, string>(scale, path));
                        }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
                list.Sort((a, b) => b.Key.CompareTo(a.Key));
                // Scale 1 requests the straight-alpha source for built-in 2x.
                list.Add(new KeyValuePair<int, string>(1, image.SourcePath));
            }
            return new Queue<KeyValuePair<int, string>>(list);
        }

        private void AdvanceUpscale()
        {
            if (upscaleWorker == null) upscaleWorker = new TextureFilter();
            while (nextAtlas < textures.Length)
            {
                var image = model.Textures[nextAtlas];
                if (upload == null)
                {
                    if (candidates == null) candidates = Sources(image);
                    if (candidates.Count == 0) { candidates = null; nextAtlas++; continue; }
                    var source = candidates.Dequeue();
                    upload = new AtlasUpload(source.Value, source.Key, image.Width, image.Height);
                    return;
                }
                if (!upload.Decoded.IsCompleted) return;
                uint replacement = 0;
                bool done = true;
                try
                {
                    if (upload.Decoded.Status != TaskStatus.RanToCompletion || !upload.Decoded.Result) return;
                    done = upscaleWorker.UploadRows(upload, textureUpscaleLimit, out replacement);
                    if (replacement == 0) return;
                    if (originals == null) originals = new uint[textures.Length];
                    originals[nextAtlas] = textures[nextAtlas];
                    textures[nextAtlas] = replacement;
                    int scale = Math.Max(2, upload.Scale);
                    image.Width *= scale;
                    image.Height *= scale;
                    textureScales[nextAtlas] = scale;
                    if (upload.Scale == 1) builtInCount++;
                    else
                    {
                        int count;
                        aiCounts.TryGetValue(scale, out count);
                        aiCounts[scale] = count + 1;
                    }
                    candidates = null;
                    nextAtlas++;
                    Invalidate();
                }
                finally
                {
                    if (done)
                    {
                        upscaleWorker.ReleaseTexture(upload.Id);
                        upload.Cancel();
                        upload = null;
                    }
                }
                return;
            }
            StopUpscale();
            textureUpscaleState = originals == null ? 2 : 1;
            if (TextureNotice != null && (originals != null || model is CubismModel))
                TextureNotice(originals != null ? TextureUpscaleMessage : "贴图增强不可用，已沿用原始贴图");
            Invalidate();
        }

        private sealed class AtlasUpload
        {
            // A cancelled 16K decode can still take seconds inside GDI+. Never
            // launch several of them at once on rapid quality/view changes.
            private static readonly object DecodeLock = new object();
            internal readonly int Scale, Width, Height;
            internal readonly Task<bool> Decoded;
            internal BitmapData Bits;
            internal uint Id;
            internal int Row;
            private Bitmap bitmap;
            private volatile bool cancelled;

            internal AtlasUpload(string path, int scale, int width, int height)
            {
                Scale = scale;
                Width = width * scale;
                Height = height * scale;
                Decoded = Task.Run(delegate {
                    lock (DecodeLock)
                    {
                        if (cancelled) return false;
                        try
                        {
                            bitmap = new Bitmap(path);
                            if (cancelled || bitmap.Width != Width || bitmap.Height != Height) return false;
                            Bits = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly,
                                scale == 1 ? System.Drawing.Imaging.PixelFormat.Format32bppArgb :
                                             System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                            return Bits.Stride == Width * 4;
                        }
                        catch (Exception) { return false; }
                    }
                });
            }

            internal void Cancel()
            {
                cancelled = true;
                Decoded.ContinueWith(delegate(Task<bool> task) {
                    if (bitmap == null) return;
                    try { if (Bits != null) bitmap.UnlockBits(Bits); }
                    finally { bitmap.Dispose(); }
                }, TaskScheduler.Default);
            }
        }

        private sealed partial class TextureFilter
        {
            private bool PrepareUpscale()
            {
                if (upscale[4] != 0) return true;
                if (activate == null || generate == null || destroy == null || bind == null ||
                    attach == null || status == null) return false;
                using (var stream = typeof(ModelSurface).Assembly.GetManifestResourceStream("AnimeUpscale.glsl"))
                {
                    if (stream == null) return false;
                    using (var reader = new StreamReader(stream))
                    {
                        var passes = reader.ReadToEnd().Split(new[] { "//!DESC" }, StringSplitOptions.None);
                        if (passes.Length != 6) return false;
                        for (int i = 0; i < 5; i++)
                        {
                            string source = Common + "//!DESC" + passes[i + 1] + "\nvoid main(){ gl_FragColor=hook(); }";
                            if (upscale[i] == 0 && !Compile(source, out upscale[i])) return false;
                        }
                    }
                }
                return true;
            }

            private static void UpscaleQuad()
            {
                glBegin(7);
                glVertex2f(-1, -1); glVertex2f(1, -1); glVertex2f(1, 1); glVertex2f(-1, 1);
                glEnd();
            }

            internal void ReleaseTexture(uint id)
            {
                if (id != 0) glDeleteTextures(1, new[] { id });
            }

            // Bound transfers per UI tick. The renderer keeps using the old
            // atlas until all rows and mip levels are valid.
            [DllImport(GL)] private static extern void glTexSubImage2D(int target, int level, int x, int y,
                int width, int height, int format, int type, IntPtr data);

            internal bool UploadRows(AtlasUpload job, int limit, out uint result)
            {
                result = 0;
                try
                {
                    if (job.Id == 0)
                    {
                        var ids = new uint[1];
                        glGenTextures(1, ids);
                        job.Id = ids[0];
                        if (job.Id == 0) return true;
                        glBindTexture(Texture2D, job.Id);
                        glTexParameteri(Texture2D, 0x2800, 0x2601);
                        glTexParameteri(Texture2D, 0x2801, 0x2601);
                        glTexParameteri(Texture2D, 0x2802, 0x812F);
                        glTexParameteri(Texture2D, 0x2803, 0x812F);
                        glTexImage2D(Texture2D, 0, Rgba, job.Width, job.Height, 0, 0x80E1, UnsignedByte, IntPtr.Zero);
                        if (glGetError() != 0) return true;
                    }
                    else glBindTexture(Texture2D, job.Id);
                    int rows = Math.Min(job.Height - job.Row, Math.Max(1, (32 << 20) / job.Bits.Stride));
                    IntPtr start = IntPtr.Add(job.Bits.Scan0, checked(job.Row * job.Bits.Stride));
                    glTexSubImage2D(Texture2D, 0, 0, job.Row, job.Width, rows, 0x80E1, UnsignedByte, start);
                    if (glGetError() != 0) return true;
                    job.Row += rows;
                    if (job.Row < job.Height) return false;
                    if (job.Scale == 1)
                    {
                        UpscaleTexture(job.Id, job.Width, job.Height, limit, out result);
                        return true;
                    }
                    var levels = Load<GenerateLevels>("glGenerateMipmap") ?? Load<GenerateLevels>("glGenerateMipmapEXT");
                    if (levels == null) return true;
                    int maxLevel = Math.Min(8, 4 + (int)Math.Ceiling(Math.Log(job.Scale, 2.0)));
                    glTexParameteri(Texture2D, 0x813D, maxLevel);
                    levels(Texture2D);
                    glTexParameteri(Texture2D, 0x2801, 0x2703);
                    if (glGetError() != 0) return true;
                    result = job.Id;
                    job.Id = 0;
                    return true;
                }
                finally { glBindTexture(Texture2D, 0); }
            }

            // Rebuild one straight-alpha RGBA atlas with Anime4K Upscale CNN x2 S.
            // Pass 1-4 keep the official 4-channel conv tensors at input size;
            // pass 5 writes the 2x depth-to-space result. Alpha is enlarged
            // bilinearly and the result is returned premultiplied.
            internal bool UpscaleTexture(uint source, int width, int height, int limit, out uint result)
            {
                result = 0;
                if (source == 0 || width < 1 || height < 1 || limit < 2) return false;
                if ((long)width * 2 > limit || (long)height * 2 > limit) return false;
                if (!PrepareUpscale()) return false;
                int outWidth = width * 2, outHeight = height * 2;
                uint[] intermediate = new uint[2];
                uint[] outputId = new uint[1];
                uint fbo = 0;
                bool ok = false;
                try
                {
                    glGenTextures(2, intermediate);
                    if (intermediate[0] == 0 || intermediate[1] == 0) return false;
                    for (int i = 0; i < 2; i++)
                    {
                        glBindTexture(Texture2D, intermediate[i]);
                        glTexParameteri(Texture2D, 0x2800, 0x2600); // NEAREST
                        glTexParameteri(Texture2D, 0x2801, 0x2600);
                        glTexParameteri(Texture2D, 0x2802, 0x812F); // CLAMP_TO_EDGE
                        glTexParameteri(Texture2D, 0x2803, 0x812F);
                        glTexImage2D(Texture2D, 0, 0x881A, width, height, 0, Rgba, UnsignedByte, IntPtr.Zero);
                        if (glGetError() != 0) return false;
                    }
                    glGenTextures(1, outputId);
                    if (outputId[0] == 0) return false;
                    glBindTexture(Texture2D, outputId[0]);
                    glTexParameteri(Texture2D, 0x2800, 0x2601); // MAG: LINEAR
                    glTexParameteri(Texture2D, 0x2801, 0x2601); // MIN: LINEAR until levels exist
                    glTexParameteri(Texture2D, 0x2802, 0x812F);
                    glTexParameteri(Texture2D, 0x2803, 0x812F);
                    glTexImage2D(Texture2D, 0, Rgba, outWidth, outHeight, 0, Rgba, UnsignedByte, IntPtr.Zero);
                    if (glGetError() != 0) return false;

                    generate(1, out fbo);
                    if (fbo == 0) return false;
                    bind(Fbo, fbo);
                    glDisable(0x0BE2); // BLEND
                    glDisable(0x0B90); // STENCIL_TEST
                    glDisable(0x3000); // ALPHA_TEST
                    glDisable(0x0B71); // DEPTH_TEST
                    glLoadIdentity();
                    glViewport(0, 0, width, height);

                    // Unit 2 holds the original for both the residual sampling and
                    // the final bilinear alpha enlargement.
                    activate(Unit2);
                    glBindTexture(Texture2D, source);
                    activate(Unit0);
                    glBindTexture(Texture2D, source);

                    for (int i = 0; i < 4; i++)
                    {
                        uint destination = (i % 2 == 0) ? intermediate[0] : intermediate[1];
                        attach(Fbo, ColorSlot, Texture2D, destination, 0);
                        if (status(Fbo) != Complete) return false;
                        use(upscale[i]);
                        UpscaleQuad();
                        if (glGetError() != 0) return false;
                        // The next pass consumes the tensor just written.
                        glBindTexture(Texture2D, destination);
                    }

                    glViewport(0, 0, outWidth, outHeight);
                    attach(Fbo, ColorSlot, Texture2D, outputId[0], 0);
                    if (status(Fbo) != Complete) return false;
                    // P4 wrote intermediate[1]; it is still bound on Unit 0.
                    use(upscale[4]);
                    UpscaleQuad();
                    if (glGetError() != 0) return false;

                    bind(Fbo, 0);
                    glBindTexture(Texture2D, outputId[0]);
                    GenerateLevels generateLevels = Load<GenerateLevels>("glGenerateMipmap") ?? Load<GenerateLevels>("glGenerateMipmapEXT");
                    if (generateLevels == null) return false;
                    // The 2x atlas needs one more level than the original 4096
                    // texture so small zoom levels keep the same filtering range.
                    int maxLevel = 0, levels = Math.Min(outWidth, outHeight);
                    while (levels > 1 && maxLevel < 8) { levels >>= 1; maxLevel++; }
                    maxLevel = Math.Min(5, maxLevel);
                    glTexParameteri(Texture2D, 0x813D, maxLevel); // TEXTURE_MAX_LEVEL
                    generateLevels(Texture2D);
                    if (glGetError() != 0) return false;
                    glTexParameteri(Texture2D, 0x2801, 0x2703); // LINEAR_MIPMAP_LINEAR after levels exist
                    if (glGetError() != 0) return false;
                    ok = true;
                    result = outputId[0];
                    return true;
                }
                finally
                {
                    bind(Fbo, 0);
                    use(0);
                    activate(Unit2);
                    glBindTexture(Texture2D, 0);
                    activate(Unit0);
                    glBindTexture(Texture2D, 0);
                    glEnable(0x0BE2);
                    if (fbo != 0) destroy(1, ref fbo);
                    glDeleteTextures(2, intermediate);
                    if (!ok && outputId[0] != 0) glDeleteTextures(1, outputId);
                }
            }
        }
    }
}
