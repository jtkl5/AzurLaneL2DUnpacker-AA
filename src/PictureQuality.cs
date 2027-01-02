using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    internal enum PictureQuality { Standard, High, Ultra }

    internal sealed partial class LivePreviewForm
    {
        private static readonly string QualityFile = Path.Combine(AppPaths.BaseDir, "preview-quality.txt");
        private static readonly string[] QualityNames = { "自然", "轻度锐化", "细节增强" };
        private static readonly string[] QualityDescriptions = {
            "保留抗锯齿，不额外锐化", "随画面变化轻微锐化（默认）", "内置增强，显存占用较高"
        };
        private readonly PreviewButton qualityButton = new PreviewButton("quality", "轻度锐化", false);
        private readonly ContextMenuStrip qualityMenu = new ContextMenuStrip();

        private void SetupQuality()
        {
            var config = AppConfig.Load();
            bool hasRealCugan = !spine && ExperimentalAi.ValidateRealCugan(ExperimentalAi.ResolveRealCugan(config)) == null;
            surface.UseAiTextures = !spine && (hasRealCugan || config.ExperimentalAiTextures || config.ExperimentalRealEsrgan);
            int saved;
            try
            {
                if (File.Exists(QualityFile) && int.TryParse(File.ReadAllText(QualityFile), out saved)
                    && saved >= 0 && saved < QualityNames.Length && (spine || saved != (int)PictureQuality.Ultra))
                    surface.Quality = (PictureQuality)saved;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            // The Live2D setting overrides the normal preview preference without overwriting it.
            if (!spine && config.LiveDetailEnhancement) surface.Quality = PictureQuality.Ultra;
            qualityButton.Font = UiTheme.F(9F, FontStyle.Bold);
            qualityMenu.Renderer = new LightMenuRenderer();
            PreviewTheme.SmoothFadeMenu(qualityMenu);
            qualityMenu.Font = UiTheme.F(9F, FontStyle.Regular);
            qualityButton.AccessibleName = "选择画面增强方式";
            qualityButton.Click += delegate {
                NoteUserInput();
                CloseMotionPicker();
                while (qualityMenu.Items.Count > 0) qualityMenu.Items[0].Dispose();
                AddQualityChoices(qualityMenu.Items);
                qualityMenu.Show(qualityButton, new Point(0, qualityButton.Height), ToolStripDropDownDirection.BelowLeft);
            };
            qualityMenu.Closed += delegate { if (!Disposing && !IsDisposed) surface.Focus(); };
            surface.QualityFallback = delegate {
                RefreshQuality();
                ShowNotice("当前显卡不支持所选效果，已切换为「" + QualityNames[(int)surface.Quality] + "」");
            };
            surface.TextureNotice = message => ShowNotice(message);
            RefreshQuality();
        }

        private void RefreshQuality()
        {
            int index = (int)surface.Quality;
            qualityButton.Text = QualityNames[index];
            SizeQualityButton();
            tips.SetToolTip(qualityButton, QualityDescription(index) + "\n只调整预览效果，不改变原图分辨率。");
        }

        private void SizeQualityButton()
        {
            int text = TextRenderer.MeasureText(qualityButton.Text, qualityButton.Font, new Size(int.MaxValue, int.MaxValue), PreviewTheme.LabelFlags).Width;
            qualityButton.Width = qualityButton.IconOnly ? Px(34) : text + Px(52);
        }

        private string QualityDescription(int index)
        {
            return index == (int)PictureQuality.Ultra && surface.UseAiTextures
                ? "优先读取 AI 贴图，无缓存时使用内置增强" : QualityDescriptions[index];
        }

        private void AddQualityChoices(ToolStripItemCollection items)
        {
            if (!spine && surface.Quality == PictureQuality.Ultra)
                items.Add(new ToolStripMenuItem("细节增强已开启 · 可在设置中关闭") { Enabled = false });
            else AddPictureModes(items);
            items.Add(new ToolStripSeparator());
            if (surface.UseAiTextures) AddAiCommands(items);
            items.Add(new ToolStripMenuItem("仅调整预览效果，原图分辨率不变") { Enabled = false });
        }

        private void AddPictureModes(ToolStripItemCollection items)
        {
            foreach (PictureQuality mode in Enum.GetValues(typeof(PictureQuality)))
            {
                if (!spine && mode == PictureQuality.Ultra) continue;
                int i = (int)mode;
                var item = new ToolStripMenuItem(QualityNames[i] + "    " + QualityDescription(i));
                item.Checked = mode == surface.Quality;
                item.Click += delegate {
                    if (mode != PictureQuality.Ultra && surface.Quality == PictureQuality.Ultra)
                        surface.RestoreOriginalTextures();
                    if (mode == PictureQuality.Ultra && surface.Quality != mode)
                        ShowNotice("正在后台加载增强贴图…");
                    surface.Quality = mode;
                    RefreshQuality();
                    surface.Invalidate();
                    SavePreference(QualityFile, i, "画面增强");
                };
                items.Add(item);
            }
        }
    }

    internal sealed partial class ModelSurface
    {
        internal PictureQuality Quality = PictureQuality.High;
        internal Action QualityFallback;
        private TextureFilter post;

        private void Enhance(int width, int height)
        {
            // Offline AI textures already carry the sharpened edges. Keeping
            // Ultra's extra Restore pass on top made high-zoom line art and
            // skin gradients look over-inked and plastic, so AI textures use
            // the unenhanced path. Models that fall back to the built-in
            // upscale (no AI cache) keep the previous Ultra enhancement.
            if (Quality == PictureQuality.Ultra && (aiCounts.Count > 0 || (filter != null && textureUpscaleState == 0)))
            {
                if (post != null) post.ReleaseTargets();
                return;
            }
            if (Quality == PictureQuality.Standard && post == null) return;
            if (post == null) post = new TextureFilter();
            var requested = Quality;
            while (Quality != PictureQuality.Standard)
            {
                if (filter != null && post.Process(Quality, width, height, filter.MeanMotion)) break;
                Quality = Quality == PictureQuality.Ultra ? PictureQuality.High : PictureQuality.Standard;
            }
            if (Quality == PictureQuality.Standard)
            {
                post.ReleaseTargets();
            }
            if (requested == PictureQuality.Ultra && Quality != requested) RestoreOriginalTextures();
            if (requested != Quality && QualityFallback != null) QualityFallback();
        }

        private sealed partial class TextureFilter
        {
            [DllImport(GL)] private static extern void glCopyTexSubImage2D(int target, int level, int dx, int dy,
                int x, int y, int width, int height);
            [DllImport(GL)] private static extern void glDeleteTextures(int count, uint[] ids);
            private delegate void ActiveUnit(int unit);
            private delegate void NewFbo(int count, out uint id);
            private delegate void DeleteFbo(int count, ref uint id);
            private delegate void BindFbo(int target, uint id);
            private delegate void AttachTarget(int target, int slot, int textureTarget, uint id, int level);
            private delegate int FboStatus(int target);
            private readonly ActiveUnit activate = Load<ActiveUnit>("glActiveTexture");
            private readonly NewFbo generate = Load<NewFbo>("glGenFramebuffers");
            private readonly DeleteFbo destroy = Load<DeleteFbo>("glDeleteFramebuffers");
            private readonly BindFbo bind = Load<BindFbo>("glBindFramebuffer");
            private readonly AttachTarget attach = Load<AttachTarget>("glFramebufferTexture2D");
            private readonly FboStatus status = Load<FboStatus>("glCheckFramebufferStatus");
            private const int Fbo = 0x8D40, ColorSlot = 0x8CE0, Complete = 0x8CD5;
            private const int Unit0 = 0x84C0, Unit2 = 0x84C2;
            private uint target;
            private uint[] textures;
            private int columns, rows;
            private uint sharp;
            private int sharpMotion;
            private readonly uint[] restore = new uint[4];
            private readonly uint[] upscale = new uint[5];

            // Draw using integer framebuffer coordinates. The network y axis points down.
            private const string Common = @"#version 130
uniform sampler2D atlas;
uniform sampler2D original;
// Rows are stored top-first, so positive y offsets move down the image.
vec4 sampleAt(vec2 d) {
    ivec2 p = ivec2(gl_FragCoord.xy) + ivec2(d.x, d.y);
    return texelFetch(atlas, clamp(p, ivec2(0), textureSize(atlas,0)-1), 0);
}
";
            private const string Sharpen = @"
uniform float motion;
void main() {
    vec4 c = sampleAt(vec2(0));
    vec3 n = sampleAt(vec2(0,1)).rgb, s = sampleAt(vec2(0,-1)).rgb;
    vec3 e = sampleAt(vec2(1,0)).rgb, w = sampleAt(vec2(-1,0)).rgb;
    vec3 lo = min(min(n,s),min(e,w)), hi = max(max(n,s),max(e,w));
    vec3 span = max(c.rgb,hi)-min(c.rgb,lo);
    float contrast = max(max(span.r,span.g),span.b);
    float gain = mix(0.68,0.16,smoothstep(0.0,0.85,motion))*smoothstep(0.012,0.075,contrast)*(1.0-0.75*smoothstep(0.25,0.72,contrast));
    vec3 boost = (c.rgb - 0.25*(n+s+e+w))*gain;
    vec3 limit = min(span*0.15,vec3(0.045))*(1.0-0.65*motion);
    gl_FragColor = vec4(c.rgb + clamp(boost,-limit,limit),c.a);
}";
            private bool Prepare(bool ultra)
            {
                if (!ultra)
                {
                    if (sharp != 0) return true;
                    if (!Compile(Common + Sharpen, out sharp)) return false;
                    sharpMotion = motion;
                    return true;
                }
                if (activate == null || generate == null || destroy == null || bind == null ||
                    attach == null || status == null) return false;
                if (restore[3] != 0) return true;
                using (var stream = typeof(ModelSurface).Assembly.GetManifestResourceStream("AnimeRestore.glsl"))
                {
                    if (stream == null) return false;
                    using (var reader = new StreamReader(stream))
                    {
                        var passes = reader.ReadToEnd().Split(new[] { "//!DESC" }, StringSplitOptions.None);
                        if (passes.Length != 5) return false;
                        for (int i = 0; i < 4; i++)
                        {
                            if (restore[i] != 0) continue;
                            string source = Common + "//!DESC" + passes[i+1] + "\nvoid main(){ gl_FragColor=hook(); }";
                            if (!Compile(source, out restore[i])) return false;
                        }
                    }
                }
                return true;
            }

            internal void ReleaseTargets()
            {
                if (textures != null) glDeleteTextures(textures.Length, textures);
                if (target != 0) destroy(1, ref target);
                target = 0;
                textures = null;
                columns = rows = 0;
            }

            private bool Allocate(int count, int w, int h)
            {
                if (textures != null && textures.Length == count && columns == w && rows == h) return true;
                ReleaseTargets();
                textures = new uint[count];
                glGenTextures(count, textures);
                if (count > 1)
                {
                    generate(1, out target);
                    if (target == 0) return false;
                    bind(Fbo, target);
                }
                for (int i = 0; i < count; ++i)
                {
                    if (textures[i] == 0) return false;
                    glBindTexture(Texture2D, textures[i]);
                    glTexParameteri(Texture2D, 0x2800, 0x2600);
                    glTexParameteri(Texture2D, 0x2801, 0x2600);
                    // Retain signed activations between convolutions.
                    glTexImage2D(Texture2D, 0, i == 0 ? 0x8058 : 0x881A, w, h, 0, Rgba, UnsignedByte, IntPtr.Zero);
                    if (glGetError() != 0) return false;
                    if (i == 0) continue;
                    attach(Fbo, ColorSlot, Texture2D, textures[i], 0);
                    if (status(Fbo) != Complete) return false;
                }
                if (target != 0) bind(Fbo, 0);
                columns = w;
                rows = h;
                return true;
            }

            private void Pass(uint shader, int src, int dst, float movement = 0)
            {
                if (dst != 0)
                {
                    bind(Fbo, target);
                    attach(Fbo, ColorSlot, Texture2D, textures[dst], 0);
                }
                else if (target != 0) bind(Fbo, 0);
                glBindTexture(Texture2D, textures[src]);
                use(shader);
                if (shader == sharp) setFloat(sharpMotion, movement);
                glBegin(7);
                glVertex2f(-1,-1); glVertex2f(1,-1); glVertex2f(1,1); glVertex2f(-1,1);
                glEnd();
            }

            internal bool Process(PictureQuality mode, int w, int h, float movement)
            {
                bool ultra = mode == PictureQuality.Ultra;
                if (!Prepare(ultra)) return false;
                try
                {
                    if (!Allocate(ultra ? 3 : 1,w,h)) return false;
                    glBindTexture(Texture2D, textures[0]);
                    glCopyTexSubImage2D(Texture2D,0,0,0,0,0,w,h);
                    if (glGetError() != 0) return false;
                    glDisable(0x0BE2);
                    glLoadIdentity();
                    if (ultra)
                    {
                        // Unit 1 belongs to the model's projected clipping masks.
                        activate(Unit2);
                        glBindTexture(Texture2D, textures[0]);
                        activate(Unit0);
                        Pass(restore[0],0,1);
                        Pass(restore[1],1,2);
                        Pass(restore[2],2,1);
                        Pass(restore[3],1,0);
                    }
                    else Pass(sharp,0,0,movement);
                    return glGetError() == 0;
                }
                finally
                {
                    if (target != 0) bind(Fbo,0);
                    use(0);
                    glEnable(0x0BE2);
                }
            }
        }
    }
}
