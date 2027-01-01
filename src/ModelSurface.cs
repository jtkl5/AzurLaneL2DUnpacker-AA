using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    // The surface owns its OpenGL context. All graphics calls run on the preview UI thread.
    internal sealed partial class ModelSurface : Control
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct PixelFormat
        {
            public ushort Size, Version;
            public uint Flags;
            public byte Type, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift;
            public byte AlphaBits, AlphaShift, AccumBits, AccumRed, AccumGreen, AccumBlue, AccumAlpha;
            public byte DepthBits, StencilBits, Aux, LayerType, Reserved;
            public uint LayerMask, VisibleMask, DamageMask;
        }

        private const string GL = "opengl32.dll";
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr handle);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr handle, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(IntPtr dc, ref PixelFormat format);
        [DllImport("gdi32.dll")] private static extern bool SetPixelFormat(IntPtr dc, int index, ref PixelFormat format);
        [DllImport("gdi32.dll")] private static extern bool SwapBuffers(IntPtr dc);
        [DllImport(GL)] private static extern IntPtr wglCreateContext(IntPtr dc);
        [DllImport(GL)] private static extern bool wglDeleteContext(IntPtr context);
        [DllImport(GL)] private static extern bool wglMakeCurrent(IntPtr dc, IntPtr context);
        [DllImport(GL)] private static extern IntPtr wglGetCurrentContext();
        [DllImport(GL)] private static extern void glGetIntegerv(int key, out int result);
        [DllImport(GL)] private static extern int glGetError();
        [DllImport(GL)] private static extern void glClearColor(float r, float g, float b, float a);
        [DllImport(GL)] private static extern void glClear(int flags);
        [DllImport(GL)] private static extern void glViewport(int x, int y, int w, int h);
        [DllImport(GL)] private static extern void glReadPixels(int x, int y, int w, int h,
            int format, int type, [Out] byte[] pixels);
        [DllImport(GL)] private static extern void glLoadIdentity();
        [DllImport(GL)] private static extern void glOrtho(double left, double right, double bottom, double top, double near, double far);
        [DllImport(GL)] private static extern void glEnable(int mode);
        [DllImport(GL)] private static extern void glDisable(int mode);
        [DllImport(GL)] private static extern void glBlendFunc(int src, int dst);
        [DllImport(GL)] private static extern void glColor4f(float r, float g, float b, float a);
        [DllImport(GL)] private static extern void glColorMask(byte r, byte g, byte b, byte a);
        [DllImport(GL)] private static extern void glAlphaFunc(int func, float threshold);
        [DllImport(GL)] private static extern void glStencilFunc(int func, int reference, uint mask);
        [DllImport(GL)] private static extern void glStencilOp(int fail, int depthFail, int pass);
        [DllImport(GL)] private static extern void glGenTextures(int count, [Out] uint[] ids);
        [DllImport(GL)] private static extern void glBindTexture(int target, uint id);
        [DllImport(GL)] private static extern void glTexParameteri(int target, int param, int value);
        [DllImport(GL)] private static extern void glTexImage2D(int target, int level, int format, int width, int height,
            int border, int sourceFormat, int type, int[] data);
        [DllImport(GL)] private static extern void glTexImage2D(int target, int level, int format, int width, int height,
            int border, int sourceFormat, int type, IntPtr data);
        [DllImport(GL)] private static extern void glEnableClientState(int mode);
        [DllImport(GL)] private static extern void glVertexPointer(int size, int type, int stride, IntPtr data);
        [DllImport(GL)] private static extern void glTexCoordPointer(int size, int type, int stride, IntPtr data);
        [DllImport(GL)] private static extern void glDrawElements(int mode, int count, int type, IntPtr indices);

        [DllImport(GL)] private static extern void glBegin(int mode);
        [DllImport(GL)] private static extern void glEnd();
        [DllImport(GL)] private static extern void glVertex2f(float x, float y);
        [DllImport(GL)] private static extern void glTexCoord2f(float u, float v);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
        [DllImport(GL, CharSet = CharSet.Ansi)] private static extern IntPtr wglGetProcAddress(string name);
        [DllImport(GL)] private static extern IntPtr wglGetCurrentDC();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate bool ChoosePixelFormatArb(IntPtr dc, int[] attributes, float[] values, uint maxFormats,
            int[] formats, out uint count);
        private static readonly int[] MultisampleCounts = new int[] { 4, 2 };
        private static readonly object PixelFormatProbeLock = new object();
        private static bool pixelFormatProbed;
        private static ChoosePixelFormatArb choosePixelFormatArb;

        public InteractionProfile Profile;
        public TouchZone SelectedZone;
        public TouchZone TimedTarget;
        private bool showZones;
        public bool ShowZones
        {
            get { return showZones; }
            set { showZones=value; hoveredTip=null; }
        }
        internal bool FollowPointer;
        internal Dictionary<string,SkinTags.Tip> Tips;
        private SkinTags.Tip Rule(TouchZone zone)
        {
            SkinTags.Tip value;
            if(Tips==null || Editing || SelectedZone!=null || zone==null || zone.ManualClick || zone.ManualDrag || string.IsNullOrEmpty(zone.Drawable)) return null;
            return Tips.TryGetValue(zone.Drawable,out value) ? value : null;
        }
        internal bool TipVisible(TouchZone zone)
        {
            if(zone==null || zone.Inactive || !ShowZones) return false;
            var rule=Rule(zone);
            var live=model as CubismModel;
            if(rule!=null && live!=null) return rule.Visible(live.SelectedLabel,InTransition);
            return !InTransition && (Editing || SelectedZone!=null || Tips==null || Tips.Count==0 || zone.ManualClick || zone.ManualDrag || string.IsNullOrEmpty(zone.Drawable));
        }
        private PointF? TipCenter(TouchZone zone,float pixels)
        {
            if(!zone.Center(model).HasValue) return null;
            var center=MarkerCenter(zone);
            var rule=Rule(zone);
            if(rule==null || !center.HasValue || pixels<=0) return center;
            float unit=PreviewTheme.Dpi(this)/96f;
            return new PointF(center.Value.X+rule.X*unit/(model.Size.X*pixels),
                center.Value.Y-rule.Y*unit/(model.Size.Y*pixels));
        }
        private TouchZone TipHit(PointF point,float pixels,bool drag)
        {
            if(!ShowZones || Editing || Tips==null || Tips.Count==0 || TimedTarget!=null || SelectedZone!=null) return null;
            TouchZone best=null;
            float nearest=float.MaxValue;
            foreach(var zone in Profile.Zones)
            {
                if(!TipVisible(zone)) continue;
                var center=TipCenter(zone,pixels);
                if(!center.HasValue) continue;
                var rule=Rule(zone);
                float dx=(point.X-center.Value.X)*pixels*model.Size.X;
                float dy=(point.Y-center.Value.Y)*pixels*model.Size.Y;
                float pad=drag ? 0 : ClickRadius-MarkerRadius;
                float x=dx/(MarkerRadius*(rule==null?1:rule.ScaleX)+pad);
                float y=dy/(MarkerRadius*(rule==null?1:rule.ScaleY)+pad);
                float distance=dx*dx+dy*dy;
                if(x*x+y*y<=1 && distance<nearest) { best=zone; nearest=distance; }
            }
            return best;
        }
        private TouchZone hoveredTip;
        private string tipText;
        private Size bubbleSize;
        internal PointF? PointerGaze
        {
            get { return FollowPointer ? GazeAt(PointToClient(Cursor.Position)) : null; }
        }
        internal PointF? GazeAt(Point pos)
        {
            if(!FollowPointer || Capture || GestureActive || Editing || InTransition || Width<1 || Height<1 || !ClientRectangle.Contains(pos)) return null;
            var p=ModelPoint(pos);
            return new PointF(Math.Max(-1,Math.Min(1,(p.X-.5f)*2)),Math.Max(-1,Math.Min(1,(.5f-p.Y)*2)));
        }
        private bool transitioning;
        public bool InTransition
        {
            get { return transitioning; }
            set { transitioning=value; if(value) hoveredTip=null; }
        }
        public bool Editing;
        public event Action<TouchZone> Tapped;
        public event Action<TouchZone> HoldReleased;
        public event Action<Point> MenuRequested;
        internal bool Immersive;
        internal bool ShowHarbor = true;
        internal string HarborCaption = "";
        internal string HarborShipName = "";
        internal bool HarborOathed;
        private string renderedShip, lastDisplayedCaption;
        private bool renderedOath;
        private float harborAlpha, captionAlpha;
        private readonly Timer hudFadeTimer = new Timer { Interval = 16 };
        private readonly System.Diagnostics.Stopwatch hudClock = new System.Diagnostics.Stopwatch();
        private readonly uint[] harborTextures = new uint[3];

        private void UpdateHudFade(float elapsed)
        {
            bool animate = Application.MessageLoop && Immersive && ready && Visible && IsHandleCreated && !Disposing && !IsDisposed;
            float hud = Immersive && ShowHarbor ? 1 : 0;
            float words = Immersive && !string.IsNullOrEmpty(HarborCaption) ? 1 : 0;
            if (words > 0) lastDisplayedCaption = HarborCaption;
            if (!animate) { harborAlpha = hud; captionAlpha = words; }
            else
            {
                harborAlpha = hud > 0 ? Math.Min(1, harborAlpha + elapsed / 180) : Math.Max(0, harborAlpha - elapsed / 180);
                captionAlpha = words > 0 ? Math.Min(1, captionAlpha + elapsed / 160) : Math.Max(0, captionAlpha - elapsed / 160);
            }
            if (captionAlpha == 0 && words == 0) lastDisplayedCaption = null;
            if (harborAlpha == hud && captionAlpha == words)
            {
                hudFadeTimer.Stop();
                hudClock.Reset();
            }
            else if (!hudFadeTimer.Enabled)
            {
                hudClock.Restart();
                hudFadeTimer.Start();
            }
        }

        internal void RefreshHarbor()
        {
            UpdateHudFade(0);
            Invalidate();
        }
        // ffmpeg supplies silent BGRA frames. Keep only the newest decoded frame.
        private sealed class SceneVideo : IDisposable
        {
            private const int W=1280, H=720;
            private readonly object gate=new object();
            private readonly System.Diagnostics.Process process;
            private byte[] next,spare;
            private bool closed;
            internal volatile bool Ended;
            internal SceneVideo(string decoder,string path)
            {
                string ext=System.IO.Path.GetExtension(path).ToLowerInvariant();
                string format=ext==".usm" ? "usm" : ext==".mp4" ? "mov" : null;
                if(format==null || !System.IO.File.Exists(path)) throw new ArgumentException("请选择本地 MP4 或 USM。");
                var info=new System.Diagnostics.ProcessStartInfo(decoder,
                    "-nostdin -loglevel error -stream_loop -1 -re -protocol_whitelist file -f "+format+" -i "+Extractor.QuoteArg(path)+
                    " -an -sn -dn -vf fps=30,scale=1280:720:force_original_aspect_ratio=increase,crop=1280:720 -pix_fmt bgra -f rawvideo pipe:1")
                    { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };
                process=System.Diagnostics.Process.Start(info);
                process.BeginErrorReadLine();
                System.Threading.Tasks.Task.Run((Action)Read);
            }
            private void Read()
            {
                try
                {
                    var stream=process.StandardOutput.BaseStream;
                    byte[] bytes=new byte[W*H*4];
                    while(true)
                    {
                        int n=0;
                        while(n<bytes.Length)
                        {
                            int got=stream.Read(bytes,n,bytes.Length-n);
                            if(got<=0) return;
                            n+=got;
                        }
                        lock(gate)
                        {
                            if(closed) return;
                            var swap=next ?? spare;
                            next=bytes;
                            spare=null;
                            bytes=swap ?? new byte[W*H*4];
                        }
                    }
                }
                catch(Exception) { }
                finally { Ended=true; }
            }
            internal bool Upload(uint texture)
            {
                lock(gate)
                {
                    if(next==null) return false;
                    var pinned=GCHandle.Alloc(next,GCHandleType.Pinned);
                    try
                    {
                        glBindTexture(Texture2D,texture);
                        glTexParameteri(Texture2D,0x2800,0x2601);
                        glTexParameteri(Texture2D,0x2801,0x2601);
                        glTexImage2D(Texture2D,0,Rgba,W,H,0,0x80E1,UnsignedByte,pinned.AddrOfPinnedObject());
                    }
                    finally { pinned.Free(); }
                    spare=next; next=null;
                    return true;
                }
            }
            public void Dispose()
            {
                lock(gate) { if(closed) return; closed=true; next=spare=null; }
                try { if(!process.HasExited) process.Kill(); } catch(InvalidOperationException) { } catch(System.ComponentModel.Win32Exception) { }
                process.Dispose();
            }
        }

        private SceneVideo video;
        internal bool HasVideoFrame;
        internal Action VideoError;
        internal void SetVideo(string decoder,string path)
        {
            var newVideo=new SceneVideo(decoder,path);
            StopVideo();
            video=newVideo;
            Invalidate();
        }

        private void StopVideo()
        {
            if(video!=null) { video.Dispose(); video=null; }
            HasVideoFrame=false;
            dirtyBackdrop=true;
        }

        private void DrawVideo(int width,int height)
        {
            if(video.Upload(harborTextures[2])) HasVideoFrame=true;
            if(video.Ended)
            {
                StopVideo();
                if(backdrop!=null) DrawBackdrop(width,height);
                if(VideoError!=null) VideoError();
                return;
            }
            if(!HasVideoFrame)
            {
                if(backdrop!=null) DrawBackdrop(width,height);
                return;
            }
            double scale=Math.Max(width/1280.0,height/720.0);
            var size=new Size((int)Math.Ceiling(1280*scale),(int)Math.Ceiling(720*scale));
            glLoadIdentity();
            glOrtho(0,width,height,0,-1,1);
            glBlendFunc(One,OneMinusSrcAlpha);
            glColor4f(1,1,1,1);
            DrawOverlay(harborTextures[2],(width-size.Width)/2,(height-size.Height)/2,size);
        }
        private Image backdrop;
        private bool dirtyBackdrop;
        private int[] frameDelays;
        private int frameIndex;
        private readonly System.Diagnostics.Stopwatch frameClock = new System.Diagnostics.Stopwatch();

        internal void SetBackdrop(Image image)
        {
            int[] delays=null;
            if(image!=null)
            {
                if(image.Width>8192 || image.Height>8192 || (long)image.Width*image.Height>32000000)
                    throw new ArgumentException("背景图尺寸过大。");
                if(ImageAnimator.CanAnimate(image))
                {
                    var times=image.GetPropertyItem(0x5100).Value;
                    delays=new int[image.GetFrameCount(System.Drawing.Imaging.FrameDimension.Time)];
                    for(int i=0;i<delays.Length;i++) delays[i]=Math.Max(20,Math.Min(60000,BitConverter.ToInt32(times,i*4)*10));
                }
            }
            StopVideo();
            if(backdrop!=null) backdrop.Dispose();
            backdrop=image;
            frameDelays=delays;
            frameIndex=0;
            dirtyBackdrop=true;
            frameClock.Restart();
            Invalidate();
        }

        private void DrawBackdrop(int width,int height)
        {
            if(frameDelays!=null && frameClock.ElapsedMilliseconds>=frameDelays[frameIndex])
            {
                frameIndex=(frameIndex+1)%frameDelays.Length;
                backdrop.SelectActiveFrame(System.Drawing.Imaging.FrameDimension.Time,frameIndex);
                frameClock.Restart();
                dirtyBackdrop=true;
            }
            if(dirtyBackdrop)
            {
                using(var image=new Bitmap(backdrop.Width,backdrop.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    using(var g=Graphics.FromImage(image)) g.DrawImageUnscaled(backdrop,0,0);
                    UploadOverlay(harborTextures[2],image);
                }
                dirtyBackdrop=false;
            }
            double scale=Math.Max(width/(double)backdrop.Width,height/(double)backdrop.Height);
            var size=new Size((int)Math.Ceiling(backdrop.Width*scale),(int)Math.Ceiling(backdrop.Height*scale));
            glLoadIdentity();
            glOrtho(0,width,height,0,-1,1);
            glBlendFunc(One,OneMinusSrcAlpha);
            glColor4f(1,1,1,1);
            DrawOverlay(harborTextures[2],(width-size.Width)/2,(height-size.Height)/2,size);
        }
        private Size harborSize, captionSize;
        private bool framesReady;
        private int overlayLimit;
        private string renderedCaption;
        private TouchZone pressedZone, dragZone;
        public Func<TouchZone, bool> CanDragZone;
        public event Action<TouchZone, PointF, PointF, bool> Dragged;
        public event Action<RectangleF> BoxDrawn;
        private Point pressed;
        internal int DragThreshold = 10;
        private bool panning, tracking, moved;
        private MouseButtons gestureButton;
        internal bool GestureActive { get { return tracking || panning; } }
        internal TouchZone HeldZone { get { return tracking && !moved && !Editing ? pressedZone : null; } }
        internal int HoldStep;
        internal readonly System.Diagnostics.Stopwatch HoldClock = new System.Diagnostics.Stopwatch();
        internal event Action UserInput;
        private RectangleF outline;

        private const int Texture2D = 0x0DE1, Float = 0x1406, UnsignedShort = 0x1403, UnsignedByte = 0x1401;
        private const int Rgba = 0x1908, AlphaTest = 0x0BC0, StencilTest = 0x0B90;
        private const int Keep = 0x1E00, Replace = 0x1E01, Equal = 0x0202, NotEqual = 0x0205;
        private const int ColorBuffer = 0x4000, StencilBuffer = 0x0400;
        private const int One = 1, OneMinusSrcAlpha = 0x0303, DestinationColor = 0x0306;
        private IntPtr dc, context;
        private PreviewModel model;
        private uint[] textures;
        private readonly uint[] markers = new uint[8];
        private float MarkerRadius
        {
            get
            {
                float radius = 13f * PreviewTheme.Dpi(this) / 96f;
                if (!model.IsolatedFigure) return radius;
                float pixels = Math.Min(Width / model.Size.X, Height / model.Size.Y) * zoom;
                float factor = model is LayeredPainting ? .025f : .055f;
                return Math.Min(radius, scene.Height * pixels * factor);
            }
        }
        // Add a small DPI-scaled margin for taps without enlarging the artwork
        // or the radius used to start a drag.
        private float ClickRadius { get { return MarkerRadius + 3f * PreviewTheme.Dpi(this) / 96f; } }

        private readonly Dictionary<TouchZone, PointF> markerPositions = new Dictionary<TouchZone, PointF>();
        private TouchZone[] activeZones = new TouchZone[0];
        private bool manualFraming;
        private string fittedPose;
        private string measuredPose;
        private RectangleF? idleSpan;
        private Size fittedSize;
        private PointF fittedOffset;
        private float fittedZoom;
        private PointF[] activeCenters = new PointF[0];
        private PointF offset;
        private Point anchor;
        private float zoom = 1;
        private int stencilLimit;
        private bool ready;
        internal string LoadingTitle = "";
        internal string LoadingStatus = "正在载入模型与贴图…";
        private readonly Timer loadingTimer = new Timer { Interval = LoadingArt.TickIntervalMs };
        private int loadingTick;
        private bool loading;
        private Bitmap loadingBuffer;
        private Font loadingTitleFont, loadingStatusFont;
        private int multisampleSamples;
        internal int MultisampleSamples { get { return multisampleSamples; } }

        public ModelSurface()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = PreviewTheme.StageLight;
            VisibleChanged += delegate {
                if (!Visible) { UpdateHudFade(0); loadingTimer.Stop(); }
                else StartLoadingTimer();
            };
            hudFadeTimer.Tick += delegate {
                float elapsed = (float)hudClock.Elapsed.TotalMilliseconds;
                hudClock.Restart();
                UpdateHudFade(elapsed);
                if (Immersive && Visible && ready) Render();
            };
            loadingTimer.Tick += delegate {
                if (ready || !Visible || IsDisposed || Disposing) { loadingTimer.Stop(); return; }
                loadingTick = (loadingTick + 1) % LoadingArt.CycleTicks;
                Invalidate();
            };
            Cursor = Cursors.Hand;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            TabStop = true;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ClassStyle |= 0x0020; // CS_OWNDC
                return parameters;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            StartLoadingTimer();
        }

        private void StartLoadingTimer()
        {
            if (loading && !ready && Visible && Application.MessageLoop && !IsDisposed && !Disposing && !loadingTimer.Enabled)
                loadingTimer.Start();
        }

        internal void BeginLoading(string title, string status)
        {
            LoadingTitle = title ?? "";
            LoadingStatus = string.IsNullOrEmpty(status) ? "正在载入模型与贴图…" : status;
            if (!loading)
            {
                loading = true;
                loadingTick = 3; // Last beat of the opening frame.
            }
            StartLoadingTimer();
            Invalidate();
        }

        internal void StopLoading()
        {
            loading = false;
            loadingTimer.Stop();
            if (loadingBuffer != null) { loadingBuffer.Dispose(); loadingBuffer = null; }
        }

        public void Initialize(PreviewModel value)
        {
            loadingTimer.Stop();
            model = value;
            EnsureArbPixelFormat();
            dc = GetDC(Handle);
            var format = DefaultPixelFormat();
            int index = ChooseMultisampleFormat(dc);
            if (index == 0 || !SetPixelFormat(dc, index, ref format))
            {
                index = ChoosePixelFormat(dc, ref format);
                if (index == 0 || !SetPixelFormat(dc, index, ref format))
                    throw new InvalidOperationException("当前显卡无法创建 OpenGL 预览画布。");
            }
            context = wglCreateContext(dc);
            if (context == IntPtr.Zero || !wglMakeCurrent(dc, context))
                throw new InvalidOperationException("无法初始化 OpenGL，请检查显卡驱动。");

            // A multisample window keeps its samples until the swap resolves them.
            // Leave the legacy single-sample path untouched when WGL MSAA is unavailable.
            int sampleBuffers = 0, samples = 0;
            glGetIntegerv(0x80A8, out sampleBuffers);
            glGetIntegerv(0x80A9, out samples);
            if (sampleBuffers > 0 && samples > 0)
            {
                multisampleSamples = samples;
                glEnable(0x809D);
            }

            int maxSize, stencil;
            glGetIntegerv(0x0D33, out maxSize);
            overlayLimit = Math.Min(maxSize, 3072);
            textureUpscaleLimit = maxSize;
            textureUpscaleState = 0;
            glGetIntegerv(0x0D57, out stencil);
            stencilLimit = (1 << Math.Min(8, stencil)) - 1;
            if (stencilLimit < 1) throw new InvalidOperationException("当前显卡不支持预览所需的蒙版缓冲区。");
            var generate = Load<GenerateLevels>("glGenerateMipmap") ?? Load<GenerateLevels>("glGenerateMipmapEXT");
            mipmapped = true;
            textures = new uint[model.Textures.Length];
            textureScales = new float[model.Textures.Length];
            for (int i = 0; i < textureScales.Length; i++) textureScales[i] = 1f;
            glGenTextures(textures.Length, textures);
            for (int i = 0; i < textures.Length; i++)
            {
                var image = model.Textures[i];
                glBindTexture(Texture2D, textures[i]);
                glTexParameteri(Texture2D, 0x2802, 0x2900);
                glTexParameteri(Texture2D, 0x2803, 0x2900);
                glTexParameteri(Texture2D, 0x2800, 0x2601);
                glTexParameteri(Texture2D, 0x2801, 0x2601);
                image.Upload(maxSize);
                image.OriginalWidth = image.Width;
                image.OriginalHeight = image.Height;
                glTexImage2D(Texture2D, 0, Rgba, image.Width, image.Height, 0, Rgba, UnsignedByte, image.Pixels);
                if (glGetError() != 0) throw new InvalidOperationException("无法加载贴图 " + (i + 1) + "，请检查显存和贴图尺寸。");
                mipmapped &= BuildLevels(generate);
                image.Pixels = null;
            }
            if (mipmapped)
            {
                var quality = new TextureFilter();
                if (quality.Initialize()) filter = quality;
            }
            glEnable(Texture2D);
            glGenTextures(markers.Length, markers);
            glGenTextures(harborTextures.Length, harborTextures);
            HasVideoFrame=false;
            dirtyBackdrop=true;
            harborSize = Size.Empty;
            tipText=null;
            UploadMarker(markers[0], false);
            UploadMarker(markers[1], true);
            for(int i=3;i<markers.Length;i++) UploadMarker(markers[i],false,i-1);
            glEnable(0x0BE2); // BLEND
            glEnableClientState(0x8074); // VERTEX_ARRAY
            glEnableClientState(0x8078); // TEXTURE_COORD_ARRAY
            glAlphaFunc(0x0204, 0.5f); // Half coverage on legacy stencil-only drivers.
            if (Array.Exists(model.Meshes, mesh => mesh.Masks.Length != 0))
            {
                clipBuffer = new ClipBuffer();
                if (!clipBuffer.Initialize()) clipBuffer = null;
            }
            ready = true;
            StopLoading();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (RecreatingHandle && loading) loadingTimer.Stop();
            else StopLoading();
            ready = false;
            UpdateHudFade(0);
            framesReady = false;
            renderedCaption = null;
            StopUpscale();
            originals = null;
            aiCounts.Clear();
            builtInCount = 0;
            upscaleWorker = null;
            clipBuffer = null;
            filter = null;
            post = null;
            if (context != IntPtr.Zero)
            {
                if (wglGetCurrentContext() == context) wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                wglDeleteContext(context);
                context = IntPtr.Zero;
            }
            if (dc != IntPtr.Zero)
            {
                ReleaseDC(Handle, dc);
                dc = IntPtr.Zero;
            }
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                StopLoading();
                hudFadeTimer.Dispose();
                loadingTimer.Dispose();
                if (loadingTitleFont != null) loadingTitleFont.Dispose();
                if (loadingStatusFont != null) loadingStatusFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private static PixelFormat DefaultPixelFormat()
        {
            return new PixelFormat
            {
                Size = (ushort)Marshal.SizeOf(typeof(PixelFormat)), Version = 1,
                Flags = 0x04 | 0x20 | 0x01, ColorBits = 32, AlphaBits = 8, StencilBits = 8
            };
        }

        // wglChoosePixelFormatARB needs a current context, but the real surface has
        // not chosen its pixel format yet. Probe it once on a tiny hidden window,
        // then restore whichever context another preview surface had made current.
        private static void EnsureArbPixelFormat()
        {
            if (pixelFormatProbed) return;
            lock (PixelFormatProbeLock)
            {
                if (pixelFormatProbed) return;
                pixelFormatProbed = true;
                IntPtr window = CreateWindowEx(0, "STATIC", "", unchecked((int)0x80000000),
                    0, 0, 16, 16, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (window == IntPtr.Zero) return;
                IntPtr windowDc = GetDC(window);
                if (windowDc == IntPtr.Zero) { DestroyWindow(window); return; }
                IntPtr previousDc = wglGetCurrentDC();
                IntPtr previousContext = wglGetCurrentContext();
                try
                {
                    PixelFormat format = DefaultPixelFormat();
                    int index = ChoosePixelFormat(windowDc, ref format);
                    if (index == 0 || !SetPixelFormat(windowDc, index, ref format)) return;
                    IntPtr probe = wglCreateContext(windowDc);
                    if (probe == IntPtr.Zero) return;
                    if (!wglMakeCurrent(windowDc, probe))
                    {
                        wglDeleteContext(probe);
                        return;
                    }
                    try
                    {
                        IntPtr address = wglGetProcAddress("wglChoosePixelFormatARB");
                        if (address != IntPtr.Zero)
                        {
                            long value = address.ToInt64();
                            if (value > 3 || value < -1)
                                choosePixelFormatArb = (ChoosePixelFormatArb)Marshal.GetDelegateForFunctionPointer(
                                    address, typeof(ChoosePixelFormatArb));
                        }
                    }
                    finally
                    {
                        if (previousContext != IntPtr.Zero) wglMakeCurrent(previousDc, previousContext);
                        else wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                        wglDeleteContext(probe);
                    }
                }
                finally
                {
                    ReleaseDC(window, windowDc);
                    DestroyWindow(window);
                }
            }
        }

        private int ChooseMultisampleFormat(IntPtr dc)
        {
            if (choosePixelFormatArb == null) return 0;
            foreach (int samples in MultisampleCounts)
            {
                int[] attributes = new int[]
                {
                    0x2001, 1,          // WGL_DRAW_TO_WINDOW_ARB
                    0x2010, 1,          // WGL_SUPPORT_OPENGL_ARB
                    0x2011, 1,          // WGL_DOUBLE_BUFFER_ARB
                    0x2013, 0x202B,     // WGL_PIXEL_TYPE_ARB = WGL_TYPE_RGBA_ARB
                    0x2014, 32,         // WGL_COLOR_BITS_ARB
                    0x201B, 8,          // WGL_ALPHA_BITS_ARB
                    0x2022, 0,          // WGL_DEPTH_BITS_ARB
                    0x2023, 8,          // WGL_STENCIL_BITS_ARB
                    0x2041, 1,          // WGL_SAMPLE_BUFFERS_ARB
                    0x2042, samples,    // WGL_SAMPLES_ARB
                    0
                };
                int[] formats = new int[1];
                uint count = 0;
                try
                {
                    if (choosePixelFormatArb(dc, attributes, null, 1, formats, out count) && count > 0)
                        return formats[0];
                }
                catch { }
            }
            return 0;
        }

        private unsafe void Draw(int index, float alpha)
        {
            var mesh = model.Meshes[index];
            if (mesh.Indices.Length == 0) return;
            if (filter != null) filter.Track(index, mesh);
            glBindTexture(Texture2D, textures[mesh.TextureIndex]);
            glColor4f(alpha * mesh.Red, alpha * mesh.Green, alpha * mesh.Blue, alpha);
            fixed (float* xy = mesh.Points, uv = mesh.UV)
            fixed (short* triangles = mesh.Indices)
            {
                glVertexPointer(2, Float, 0, (IntPtr)xy);
                glTexCoordPointer(2, Float, 0, (IntPtr)uv);
                glDrawElements(4, mesh.Indices.Length, UnsignedShort, (IntPtr)triangles);
            }
        }

        // A mask is the union of the source texture alphas, independent of their
        // displayed opacity. Keep it offscreen so the scene alpha used by MeasureScene survives.
        private sealed class ClipBuffer
        {
            private const int Texture0 = 0x84C0, Texture1 = 0x84C1;
            private const int Framebuffer = 0x8D40, ColorAttachment = 0x8CE0, Complete = 0x8CD5;
            private const int TexEnv = 0x2300, TexEnvMode = 0x2200, Combine = 0x8570;
            private const int OperandRgb = 0x8590, OperandAlpha = 0x8598, SrcAlpha = 0x0302;
            private const int TexGenS = 0x0C60, TexGenT = 0x0C61, S = 0x2000, T = 0x2001;
            private const int TexGenMode = 0x2500, ObjectLinear = 0x2401, ObjectPlane = 0x2501;

            [DllImport(GL)] private static extern void glTexEnvi(int target, int param, int value);
            [DllImport(GL)] private static extern void glTexGeni(int coord, int param, int value);
            [DllImport(GL)] private static extern void glTexGenfv(int coord, int param, float[] values);
            private delegate void ActiveTexture(int unit);
            private delegate void GenFramebuffers(int count, out uint id);
            private delegate void BindFramebuffer(int target, uint id);
            private delegate void AttachTexture(int target, int slot, int textureTarget, uint id, int level);
            private delegate int CheckStatus(int target);

            private readonly ActiveTexture active = Load<ActiveTexture>("glActiveTexture");
            private readonly GenFramebuffers generate = Load<GenFramebuffers>("glGenFramebuffers");
            private readonly BindFramebuffer bind = Load<BindFramebuffer>("glBindFramebuffer");
            private readonly AttachTexture attach = Load<AttachTexture>("glFramebufferTexture2D");
            private readonly CheckStatus status = Load<CheckStatus>("glCheckFramebufferStatus");
            private uint buffer, texture;
            private int width, height;
            private int[] previous;

            public bool Initialize()
            {
                if (active == null || generate == null || bind == null || attach == null || status == null)
                    return false;
                int units;
                glGetIntegerv(0x84E2, out units); // MAX_TEXTURE_UNITS
                if (units < 2) return false;
                generate(1, out buffer);
                var ids = new uint[1];
                glGenTextures(1, ids);
                texture = ids[0];
                if (buffer == 0 || texture == 0) return false;
                active(Texture1);
                glBindTexture(Texture2D, texture);
                glTexParameteri(Texture2D, 0x2802, 0x812F); // CLAMP_TO_EDGE
                glTexParameteri(Texture2D, 0x2803, 0x812F);
                glTexParameteri(Texture2D, 0x2800, 0x2601);
                glTexParameteri(Texture2D, 0x2801, 0x2601);
                glTexEnvi(TexEnv, TexEnvMode, Combine);
                glTexGeni(S, TexGenMode, ObjectLinear);
                glTexGeni(T, TexGenMode, ObjectLinear);
                glEnable(TexGenS);
                glEnable(TexGenT);
                active(Texture0);
                return glGetError() == 0;
            }

            public bool BeginFrame(int w, int h, float scale, float x, float y)
            {
                previous = null;
                active(Texture1);
                if (width != w || height != h)
                {
                    width = w;
                    height = h;
                    glBindTexture(Texture2D, texture);
                    glTexImage2D(Texture2D, 0, 0x8058, w, h, 0, Rgba, UnsignedByte, null); // GL_RGBA8
                    bind(Framebuffer, buffer);
                    attach(Framebuffer, ColorAttachment, Texture2D, texture, 0);
                    bool valid = status(Framebuffer) == Complete && glGetError() == 0;
                    bind(Framebuffer, 0);
                    glBindTexture(Texture2D, 0);
                    if (!valid)
                    {
                        active(Texture0);
                        return false;
                    }
                }
                // Project the animated positions into the mask with the same transform as glOrtho.
                glTexGenfv(S, ObjectPlane, new[] { scale / w, 0, 0, x / w });
                glTexGenfv(T, ObjectPlane, new[] { 0, scale / h, 0, 1 - y / h });
                active(Texture0);
                return true;
            }

            private bool Matches(int[] masks)
            {
                if (previous == null || previous.Length != masks.Length) return false;
                for (int i = 0; i < masks.Length; i++)
                    if (previous[i] != masks[i]) return false;
                return true;
            }

            public void BeginMesh(ModelSurface surface, PreviewModel.Mesh mesh)
            {
                if (!Matches(mesh.Masks))
                {
                    // Never expose the color attachment to maskTex while writing coverage.
                    EndMesh();
                    bind(Framebuffer, buffer);
                    glClearColor(0, 0, 0, 0);
                    glClear(ColorBuffer);
                    glBlendFunc(One, OneMinusSrcAlpha);
                    foreach (int index in mesh.Masks)
                        surface.Draw(index, 1);
                    bind(Framebuffer, 0);
                    previous = mesh.Masks;
                }
                // Modulate both premultiplied RGB and alpha, inverting only after union.
                int coverage = (mesh.Flags & 8) == 0 ? SrcAlpha : OneMinusSrcAlpha;
                active(Texture1);
                glBindTexture(Texture2D, texture);
                glTexEnvi(TexEnv, OperandRgb, coverage);
                glTexEnvi(TexEnv, OperandAlpha, coverage);
                glEnable(Texture2D);
                active(Texture0);
            }

            public void EndMesh()
            {
                active(Texture1);
                glDisable(Texture2D);
                glBindTexture(Texture2D, 0);
                active(Texture0);
            }
        }

        private ClipBuffer clipBuffer;

        private void StencilMask(PreviewModel.Mesh mesh, int reference)
        {
            glEnable(StencilTest);
            glEnable(AlphaTest);
            glColorMask(0, 0, 0, 0);
            glStencilFunc(0x0207, reference, 255); // ALWAYS
            glStencilOp(Keep, Keep, Replace);
            foreach (int mask in mesh.Masks)
                Draw(mask, 1);
            glColorMask(1, 1, 1, 1);
            glDisable(AlphaTest);
            glStencilOp(Keep, Keep, Keep);
            glStencilFunc((mesh.Flags & 8) != 0 ? NotEqual : Equal, reference, 255);
        }

        private RectangleF scene;

        private void MeasureScene()
        {
            // Probe the unmarked resting pose in the back buffer once. Leave room
            // outside the exported canvas for shifted and oversized backgrounds.
            // GL packs each alpha row on a four-byte boundary.
            int w = Math.Min(480, Width) & ~3, h = Math.Min(360, Height);
            float scale = Math.Min(w / model.Size.X, h / model.Size.Y) / 1.5f;
            // Keep the original level-zero alpha probe for framing and hit
            // coordinates. Only the displayed artwork uses the new filters.
            DrawScene(w, h, scale, PointF.Empty, true);
            foreach (uint id in textures)
            {
                glBindTexture(Texture2D, id);
                glTexParameteri(Texture2D, 0x2802, 0x812F); // CLAMP_TO_EDGE
                glTexParameteri(Texture2D, 0x2803, 0x812F);
                if (mipmapped) glTexParameteri(Texture2D, 0x2801, 0x2703); // LINEAR_MIPMAP_LINEAR
            }
            var alpha = new byte[w * h];
            glReadPixels(0, 0, w, h, 0x1906, UnsignedByte, alpha); // GL_ALPHA
            scene = new RectangleF(0, 0, model.Size.X, model.Size.Y);
            var rect = SceneBounds(alpha, w, h, out model.IsolatedFigure);
            if (rect.Width >= 12 && rect.Height >= 12)
            {
                scene = new RectangleF(model.Size.X * .5f + (rect.Left - w * .5f) / scale,
                    model.Size.Y * .5f + (h * .5f - rect.Bottom) / scale,
                    rect.Width / scale, rect.Height / scale);
            }
        }

        // A Live2D model can be a cutout or a complete backdrop. Measure both
        // the outer silhouette and the largest solid rectangle in one pass.
        private static Rectangle SceneBounds(byte[] alpha, int w, int h, out bool isolated)
        {
            var heights = new int[w + 1];
            var stack = new int[w + 1];
            var best = Rectangle.Empty;
            int left = w, top = h, right = 0, bottom = 0, visible = 0;
            for (int y = 0; y < h; y++)
            {
                int count = 0;
                for (int x = 0; x <= w; x++)
                {
                    if (x < w && alpha[y * w + x] >= 96)
                    {
                        heights[x]++;
                        left = Math.Min(left, x);
                        right = Math.Max(right, x + 1);
                        top = Math.Min(top, y);
                        bottom = y + 1;
                        visible++;
                    }
                    else heights[x] = 0;
                    while (count > 0 && heights[stack[count - 1]] > heights[x])
                    {
                        int height = heights[stack[--count]];
                        int start = count == 0 ? 0 : stack[count - 1] + 1;
                        if ((x - start) * height > best.Width * best.Height)
                            best = new Rectangle(start, y + 1 - height, x - start, height);
                    }
                    stack[count++] = x;
                }
            }
            // On a cutout the solid rectangle can be just one limb. Fit the
            // complete figure, but keep background fill for rectangular scenes.
            int solid = best.Width * best.Height;
            int area = (right - left) * (bottom - top);
            bool sparse = visible < area * .45f && solid < area * .25f;
            isolated = right - left >= 12 && bottom - top >= 12 &&
                (solid * 2 < visible || sparse);
            return isolated ? Rectangle.FromLTRB(left, top, right, bottom) : best;
        }

        private void CenterView()
        {
            if (scene.IsEmpty || Width < 1 || Height < 1) return;
            manualFraming = false;
            fittedSize = Size.Empty;
            fittedPose = null;
            markerPositions.Clear();
            // The initial silhouette is a single frame. Allow room for motion
            // on both sides of a transparent Live2D figure.
            float pixels = model.IsolatedFigure
                ? Math.Min(Width / scene.Width, Height / scene.Height) * (model is CubismModel ? .88f : .96f)
                : Math.Max(Width / scene.Width, Height / scene.Height) * 1.025f;
            zoom = pixels / Math.Min(Width / model.Size.X, Height / model.Size.Y);
            offset = new PointF((model.Size.X * .5f - scene.X - scene.Width * .5f) * pixels,
                (model.Size.Y * .5f - scene.Y - scene.Height * .5f) * pixels);
            // Keep the head in frame when a wide viewport crops a painted background.
            RectangleF head;
            if (model is LayeredPainting && !model.IsolatedFigure && model.TryTouchBounds("TouchHead", out head))
            {
                float top = (head.Top * model.Size.Y - scene.Y) * pixels;
                float crop = Math.Max(0, (scene.Height * pixels - Height) * .5f);
                offset.Y += Math.Min(crop, Math.Max(0, crop - top + MarkerRadius));
            }
            // A transparent figure has its own frame, independent of window aspect.
            if (model.IsolatedFigure)
            {
                model.TouchFrame = new RectangleF(scene.X / model.Size.X, scene.Y / model.Size.Y,
                    scene.Width / model.Size.X, scene.Height / model.Size.Y);
                return;
            }
            // Generic Spine points are fractions of the visible picture.
            // User-drawn boxes and Live2D meshes use the original model space.
            float w = Width / (pixels * model.Size.X), h = Height / (pixels * model.Size.Y);
            model.TouchFrame = new RectangleF(.5f - (.5f + offset.X / Width) * w,
                .5f - (.5f + offset.Y / Height) * h, w, h);
        }

        internal void TargetsChanged()
        {
            measuredPose = null;
            markerPositions.Clear();
        }

        // Update hit targets every frame but fit the camera only once per pose and viewport.
        private void LayoutControls()
        {
            markerPositions.Clear();
            if (model == null || Profile == null || InTransition ||
                scene.IsEmpty || Width < 64 || Height < 64) return;
            if (activeCenters.Length < Profile.Zones.Count)
            {
                activeCenters = new PointF[Profile.Zones.Count];
                activeZones = new TouchZone[Profile.Zones.Count];
            }
            int count = 0;
            float left = float.MaxValue, right = float.MinValue, top = left, bottom = right;
            float nearest = float.MaxValue;
            foreach (var zone in Profile.Zones)
            {
                var center = zone.Center(model);
                if (!center.HasValue) continue;
                var p = new PointF((center.Value.X - .5f) * model.Size.X,
                                   (center.Value.Y - .5f) * model.Size.Y);
                for (int i = 0; i < count; i++)
                {
                    float dx = p.X - activeCenters[i].X, dy = p.Y - activeCenters[i].Y;
                    nearest = Math.Min(nearest, dx * dx + dy * dy);
                }
                activeZones[count] = zone;
                activeCenters[count++] = p;
                left = Math.Min(left, p.X); right = Math.Max(right, p.X);
                top = Math.Min(top, p.Y); bottom = Math.Max(bottom, p.Y);
            }
            float unit = Math.Min(Width / model.Size.X, Height / model.Size.Y);
            float pixels = unit * zoom;
            var live = model as CubismModel;
            string pose = live == null ? null : live.SelectedLabel;
            if (!manualFraming && !Editing && !Capture &&
                (fittedSize != ClientSize || fittedPose != pose))
            {
                // Reuse an idle's travel range on resize, including changes to
                // full screen. Some timed stages start with no visible target.
                if (live != null && pose != null)
                {
                    if (measuredPose != pose)
                    {
                        var states = Profile.States;
                        bool timed = states != null && states.Timed != null && states.Timed.ContainsKey(pose);
                        measuredPose = live.MeasureIdleTargets(Profile.Zones, timed, out idleSpan) ? pose : null;
                    }
                    if (measuredPose == pose && idleSpan.HasValue)
                    {
                        var span = idleSpan.Value;
                        left = Math.Min(left, (span.Left - .5f) * model.Size.X);
                        right = Math.Max(right, (span.Right - .5f) * model.Size.X);
                        top = Math.Min(top, (span.Top - .5f) * model.Size.Y);
                        bottom = Math.Max(bottom, (span.Bottom - .5f) * model.Size.Y);
                    }
                }
                if (left > right) return;
                if (fittedSize == ClientSize && fittedPose != pose)
                {
                    CenterView();
                    pixels = unit * zoom;
                }
                // Reserve space for animated targets on both axes.
                float padX = Math.Min(Width * .2f, Math.Max(2 * MarkerRadius, Width * .10f));
                float padY = Math.Min(Height * .2f, Math.Max(2 * MarkerRadius, Height * .12f));
                // Wide background paintings scale with width. Leave vertical
                // room for their moving slots without replaying Spine physics.
                if (live == null && !model.IsolatedFigure)
                    padY = Math.Max(padY, Math.Min(Height * .25f, Width * .07f));
                // Tall groups often unfold downward as a seated or reclining pose changes.
                float padBottom = live != null && (bottom - top) * pixels > Height * .65f ? Height * .30f : padY;
                float limit = Math.Min((Width - 2 * padX) / Math.Max(.001f, right - left),
                                       (Height - padY - padBottom) / Math.Max(.001f, bottom - top));
                if (pixels > limit)
                {
                    offset = new PointF(offset.X * limit / pixels, offset.Y * limit / pixels);
                    pixels = limit;
                    zoom = pixels / unit;
                }
                offset.X = FitAxis(offset.X, Width, left * pixels, right * pixels, padX);
                offset.Y = Math.Max(-Height * .5f + padY - top * pixels,
                    Math.Min(offset.Y, Height * .5f - padBottom - bottom * pixels));
                fittedPose = pose;
                fittedSize = ClientSize;
                fittedOffset = offset;
                fittedZoom = zoom;
            }
            float gap = 2 * ClickRadius + 3;
            if (count > 1 && nearest * pixels * pixels < gap * gap)
                SeparateMarkers(count, pixels, gap);
        }

        // Project only crowded markers apart. Keep the original mesh and saved
        // boxes unchanged, and use the same temporary centres for mouse input.
        private void SeparateMarkers(int count, float pixels, float gap)
        {
            float x0 = Width * .5f + offset.X, y0 = Height * .5f + offset.Y;
            float edge = ClickRadius + 1;
            for (int i = 0; i < count; i++)
                activeCenters[i] = new PointF(x0 + activeCenters[i].X * pixels,
                                              y0 + activeCenters[i].Y * pixels);
            for (int pass = 0; pass < 12; pass++)
            {
                bool moved = false;
                for (int i = 1; i < count; i++)
                for (int j = 0; j < i; j++)
                {
                    var a = activeCenters[i];
                    var b = activeCenters[j];
                    float dx = a.X - b.X, dy = a.Y - b.Y;
                    float distance = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (distance >= gap - .05f) continue;
                    float push = (gap - distance) * .5f;
                    dx = distance < .001f ? push : dx * push / distance;
                    dy = distance < .001f ? 0 : dy * push / distance;
                    activeCenters[i] = MoveMarker(a, dx, dy, edge);
                    activeCenters[j] = MoveMarker(b, -dx, -dy, edge);
                    moved = true;
                }
                if (!moved) break;
            }
            for (int i = 0; i < count; i++)
            {
                var p = activeCenters[i];
                markerPositions[activeZones[i]] = new PointF(.5f + (p.X-x0)/(model.Size.X*pixels),
                                                             .5f + (p.Y-y0)/(model.Size.Y*pixels));
            }
        }

        private PointF MoveMarker(PointF p, float dx, float dy, float edge)
        {
            // Manual pan/zoom can intentionally leave controls off screen.
            if (p.X < 0 || p.Y < 0 || p.X > Width || p.Y > Height) return p;
            return new PointF(Math.Max(edge, Math.Min(Width-edge, p.X+dx)),
                              Math.Max(edge, Math.Min(Height-edge, p.Y+dy)));
        }

        private PointF? MarkerCenter(TouchZone zone)
        {
            PointF p;
            return markerPositions.TryGetValue(zone, out p) ? p : zone.Center(model);
        }

        internal TouchZone EnclosedMarker(RectangleF box)
        {
            TouchZone result = null;
            float best = float.MaxValue;
            foreach (var zone in Profile.Zones)
            {
                if (string.IsNullOrEmpty(zone.Drawable) || !zone.Center(model).HasValue) continue;
                PointF? p = MarkerCenter(zone);
                if (!p.HasValue || !box.Contains(p.Value)) continue;
                float dx = (p.Value.X - box.X - box.Width / 2) * model.Size.X;
                float dy = (p.Value.Y - box.Y - box.Height / 2) * model.Size.Y;
                float distance = dx * dx + dy * dy;
                if (distance >= best) continue;
                best = distance;
                result = zone;
            }
            return result;
        }

        private static float FitAxis(float shift, int extent, float low, float high, float pad)
        {
            float inner = extent * .5f - pad;
            if (low + shift < -inner) return -inner - low;
            if (high + shift > inner) return inner - high;
            return shift;
        }

        internal void ResetMotionSampling()
        {
            if (filter != null) filter.ResetMotion();
        }

        public void Render()
        {
            if (!ready || Width < 1 || Height < 1) return;
            // Two views can briefly coexist while switching an L2D+ skin.
            if (wglGetCurrentContext() != context && !wglMakeCurrent(dc, context)) return;
            if (Quality == PictureQuality.Ultra) StartUpscale();
            if (scene.IsEmpty && Width >= 32 && Height >= 32)
            {
                MeasureScene();
                CenterView();
            }
            LayoutControls();
            float pixels = Math.Min(Width / model.Size.X, Height / model.Size.Y) * zoom;
            DrawScene(Width, Height, pixels, offset, false);
            if (Immersive && Width >= 128 && Height >= 72) DrawHarbor();
            if (ShowZones && Profile != null && (!InTransition || (Tips!=null && Tips.Count>0))) DrawZones(pixels);
            SwapBuffers(dc);
        }

        // Render one selected clip on a separate GL context, with the current
        // pan and zoom mapped to the center crop of the source viewport.
        internal void WriteWallpaper(string path,string label,string encoder,string target,
            int frames,System.Threading.CancellationToken cancel,Action<int> progress)
        {
            const int w=3840,h=2160;
            if(System.IO.File.Exists(target)) throw new System.IO.IOException("请指定新的文件名。");
            string temp=target+"."+Guid.NewGuid().ToString("N")+".part.mp4";
            float factor=Math.Max(w/(float)Math.Max(1,Width),h/(float)Math.Max(1,Height));
            var delta=new PointF(offset.X*factor,offset.Y*factor);
            float pixels=Math.Min(Width/model.Size.X,Height/model.Size.Y)*zoom*factor;
            var color=BackColor;
            cancel.ThrowIfCancellationRequested();
            using(PreviewModel copy=path.EndsWith(".model3.json",StringComparison.OrdinalIgnoreCase)
                ? new CubismModel(path) : SpineRuntime.Open(path))
            using(var canvas=new ModelSurface {Size=new Size(w,h),BackColor=color})
            {
                var clip=copy.Clips.Find(c=>c.Label==label);
                if(clip==null) throw new InvalidOperationException("没有该动作。");
                canvas.Initialize(copy);
                copy.SelectClip(clip);
                byte[] bytes=new byte[w*h*4];
                var info=new System.Diagnostics.ProcessStartInfo(encoder,
                    "-nostdin -n -loglevel error -f rawvideo -pixel_format rgba -video_size 3840x2160 -framerate 60 -i pipe:0 -vf vflip -an -c:v libx264 -threads 4 -preset veryfast -crf 18 -pix_fmt yuv420p "+Extractor.QuoteArg(temp))
                    { UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true };
                try
                {
                    using(var process=System.Diagnostics.Process.Start(info))
                    {
                        var errors=process.StandardError.ReadToEndAsync();
                        try
                        {
                            using(var stream=process.StandardInput.BaseStream)
                            {
                                for(int i=0;i<frames;i++)
                                {
                                    cancel.ThrowIfCancellationRequested();
                                    copy.Apply(i/60f);
                                    canvas.DrawScene(w,h,pixels,delta,false);
                                    glReadPixels(0,0,w,h,Rgba,UnsignedByte,bytes);
                                    if(glGetError()!=0) throw new InvalidOperationException("显卡无法完成 4K 离屏渲染。");
                                    stream.Write(bytes,0,bytes.Length);
                                    if(progress!=null) progress(i+1);
                                }
                            }
                            if(!process.WaitForExit(60000)) throw new TimeoutException("视频编码超时。");
                            cancel.ThrowIfCancellationRequested();
                            if(process.ExitCode!=0) throw new InvalidOperationException(errors.Result);
                        }
                        finally
                        {
                            if(!process.HasExited) { process.Kill(); process.WaitForExit(3000); }
                        }
                    }
                    System.IO.File.Move(temp,target);
                }
                finally { if(System.IO.File.Exists(temp)) System.IO.File.Delete(temp); }
            }
        }

        private void DrawScene(int width, int height, float pixels, PointF shift, bool probe)
        {
            float units = pixels * model.Scale;
            float x = width * 0.5f + shift.X + pixels * (model.Origin.X - model.Size.X * 0.5f);
            float y = height * 0.5f + shift.Y + pixels * (model.Origin.Y - model.Size.Y * 0.5f);
            glViewport(0, 0, width, height);
            glLoadIdentity();
            glOrtho(-x / units, (width - x) / units, (y - height) / units, y / units, -1, 1);
            glClearColor(BackColor.R / 255f, BackColor.G / 255f, BackColor.B / 255f, probe ? 0 : 1);
            glClear(ColorBuffer | StencilBuffer);
            if(!probe && (backdrop!=null || video!=null))
            {
                try { if(video!=null) DrawVideo(width,height); else DrawBackdrop(width,height); }
                catch(Exception) { SetBackdrop(null); }
                glLoadIdentity();
                glOrtho(-x / units, (width - x) / units, (y - height) / units, y / units, -1, 1);
            }
            if (clipBuffer != null && !clipBuffer.BeginFrame(width, height, units, x, y))
                clipBuffer = null;
            if (filter != null && !probe) filter.Begin(model.Meshes.Length, units, x, y, textureScales);
            try
            {
                int reference = 0;
                foreach (int i in model.Order)
                {
                    var mesh = model.Meshes[i];
                    float opacity = mesh.Alpha * model.Opacity;
                    if (opacity <= 0 || mesh.Indices.Length == 0) continue;
                    bool masked = mesh.Masks.Length > 0;
                    if (masked && clipBuffer != null) clipBuffer.BeginMesh(this, mesh);
                    else if (masked)
                    {
                        if (reference == stencilLimit)
                        {
                            glClear(StencilBuffer);
                            reference = 0;
                        }
                        StencilMask(mesh, ++reference);
                    }
                    if (mesh.ScreenBlend) glBlendFunc(One, 0x0301); // ONE_MINUS_SRC_COLOR
                    else if ((mesh.Flags & 1) != 0) glBlendFunc(One, One);
                    else if ((mesh.Flags & 2) != 0) glBlendFunc(DestinationColor, OneMinusSrcAlpha);
                    else glBlendFunc(One, OneMinusSrcAlpha);
                    bool filteredMask = masked && clipBuffer != null && filter != null && !probe;
                    if (filteredMask) filter.Mask((mesh.Flags & 8) == 0 ? 1 : 2);
                    Draw(i, opacity);
                    if (filteredMask) filter.Mask(0);
                    if (masked && clipBuffer != null) clipBuffer.EndMesh();
                    else if (masked) glDisable(StencilTest);
                }
            }
            finally { if (filter != null && !probe) filter.End(); }
            if (!probe) Enhance(width, height);
        }

        // Screen-space pass. It is independent of camera, mesh bounds and hit testing.
        private void DrawHarbor()
        {
            UpdateHudFade(0);
            if (renderedShip != HarborShipName || renderedOath != HarborOathed)
            {
                renderedShip = HarborShipName;
                renderedOath = HarborOathed;
                framesReady = false;
                renderedCaption = null;
            }
            if (!ShowHarbor && harborAlpha == 0 && lastDisplayedCaption == null) return;
            float ratio = Math.Min(1f, (float)overlayLimit / Math.Max(Width, Height));
            var size = new Size(Math.Max(1, (int)(Width * ratio)), Math.Max(1, (int)(Height * ratio)));
            if (size != harborSize)
            {
                harborSize = size;
                renderedCaption = null;
                framesReady = false;
            }
            glLoadIdentity();
            glOrtho(0, size.Width, size.Height, 0, -1, 1);
            glBlendFunc(One, OneMinusSrcAlpha);
            float ha = PreviewTheme.EaseOut(harborAlpha), ca = PreviewTheme.EaseOut(captionAlpha);
            try
            {
                if (ShowHarbor || ha > 0)
                {
                    if (!framesReady)
                    {
                        using (var image = HarborArt.Frames(size, HarborShipName, HarborOathed))
                            UploadOverlay(harborTextures[0], image);
                        framesReady = true;
                    }
                    glColor4f(ha, ha, ha, ha);
                    DrawOverlay(harborTextures[0], 0, 0, size);
                }
                if (lastDisplayedCaption == null) return;
                if (renderedCaption != lastDisplayedCaption)
                {
                    using (var image = HarborArt.Caption(size, lastDisplayedCaption, HarborShipName))
                    {
                        UploadOverlay(harborTextures[1], image);
                        captionSize = image.Size;
                    }
                    renderedCaption = lastDisplayedCaption;
                }
                int margin = (int)Math.Round(HarborArt.Scale(size) * (36 + 51 * ha));
                glColor4f(ca, ca, ca, ca);
                DrawOverlay(harborTextures[1], (size.Width - captionSize.Width) / 2,
                    size.Height - margin - captionSize.Height, captionSize);
            }
            finally { glColor4f(1, 1, 1, 1); }
        }

        private static void UploadOverlay(uint texture, Bitmap image)
        {
            glBindTexture(Texture2D, texture);
            glTexParameteri(Texture2D, 0x2802, 0x812F);
            glTexParameteri(Texture2D, 0x2803, 0x812F);
            glTexParameteri(Texture2D, 0x2800, 0x2601);
            glTexParameteri(Texture2D, 0x2801, 0x2601);
            var bits = image.LockBits(new Rectangle(Point.Empty, image.Size),
                System.Drawing.Imaging.ImageLockMode.ReadOnly, image.PixelFormat);
            try { glTexImage2D(Texture2D, 0, Rgba, image.Width, image.Height, 0, 0x80E1, UnsignedByte, bits.Scan0); }
            finally { image.UnlockBits(bits); }
        }

        private static void DrawOverlay(uint texture, int x, int y, Size size)
        {
            glBindTexture(Texture2D, texture);
            glBegin(7);
            glTexCoord2f(0, 0); glVertex2f(x, y);
            glTexCoord2f(1, 0); glVertex2f(x + size.Width, y);
            glTexCoord2f(1, 1); glVertex2f(x + size.Width, y + size.Height);
            glTexCoord2f(0, 1); glVertex2f(x, y + size.Height);
            glEnd();
        }

        private void DrawZones(float pixels)
        {
            glLoadIdentity();
            glOrtho(0, Width, Height, 0, -1, 1);
            glBlendFunc(One, OneMinusSrcAlpha);
            glColor4f(1, 1, 1, 1);
            if (TimedTarget != null && !InTransition)
            {
                DrawMarker(MarkerCenter(TimedTarget), markers[1], pixels);
                return;
            }
            foreach (var zone in Profile.Zones)
                {
                if(!TipVisible(zone)) continue;
                var rule=Rule(zone);
                int style=zone==SelectedZone ? 1 : 0;
                if(style==0 && rule!=null && !string.IsNullOrEmpty(rule.Icon) && rule.Icon.Length==7)
                    style=rule.Icon[6]-'2'+3;
                DrawMarker(TipCenter(zone,pixels),markers[style],pixels,rule);
            }
            if (!outline.IsEmpty)
                DrawMarker(new PointF(outline.X + outline.Width / 2, outline.Y + outline.Height / 2), markers[1], pixels);
            if(hoveredTip!=null && !Capture && !Editing && TipVisible(hoveredTip) && Profile.Zones.Contains(hoveredTip))
                DrawTip(hoveredTip,pixels);
        }

        private void DrawTip(TouchZone zone,float pixels)
        {
            var center=TipCenter(zone,pixels);
            if(!center.HasValue || Width<90 || Height<55) return;
            string label=(zone.Name ?? zone.Drawable ?? "互动")+"  "+(string.IsNullOrEmpty(zone.Drag)?"点击":string.IsNullOrEmpty(zone.Click)?"滑动":"点击 / 滑动");
            if(tipText!=label || bubbleSize.Width>Width)
            {
                tipText=label;
                int pad=Math.Max(6,8*PreviewTheme.Dpi(this)/96);
                using(var font=UiTheme.F(9,FontStyle.Bold))
                {
                    Size text=TextRenderer.MeasureText(label,font);
                    bubbleSize=new Size(Math.Min(Width,Math.Min(340,text.Width+pad*2)),text.Height+pad*2);
                    using(var bmp=new Bitmap(bubbleSize.Width,bubbleSize.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                    {
                        using(var graphics=Graphics.FromImage(bmp))
                        {
                            graphics.Clear(Color.FromArgb(225,15,39,70));
                            using(var format=new StringFormat {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
                                graphics.DrawString(label,font,Brushes.White,new RectangleF(0,0,bmp.Width,bmp.Height),format);
                        }
                        UploadOverlay(markers[2],bmp);
                    }
                }
            }
            int x=(int)(Width*.5f+offset.X+(center.Value.X-.5f)*model.Size.X*pixels);
            int y=(int)(Height*.5f+offset.Y+(center.Value.Y-.5f)*model.Size.Y*pixels);
            int top=y-bubbleSize.Height-20;
            DrawOverlay(markers[2],Math.Max(0,Math.Min(Width-bubbleSize.Width,x-bubbleSize.Width/2)),
                Math.Max(0,Math.Min(Height-bubbleSize.Height,top<0?y+20:top)),bubbleSize);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ready) { Render(); return; }
            if (Width < 1 || Height < 1) return;
            PaintLoading();
            e.Graphics.DrawImageUnscaled(loadingBuffer, 0, 0);
        }

        internal Bitmap CaptureLoadingSnapshot()
        {
            if (ready || ClientSize.Width <= 0 || ClientSize.Height <= 0) return null;
            PaintLoading();
            return (Bitmap)loadingBuffer.Clone();
        }

        private void PaintLoading()
        {
            if (loadingBuffer == null || loadingBuffer.Size != ClientSize)
            {
                if (loadingBuffer != null) loadingBuffer.Dispose();
                loadingBuffer = new Bitmap(ClientSize.Width, ClientSize.Height,
                    System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            }
            using (Graphics bg = Graphics.FromImage(loadingBuffer))
            {
                bool dark = BackColor.R < 128;
                Rectangle rect = new Rectangle(0, 0, Width, Height);
                LoadingArt.DrawStageBackdrop(bg, rect, dark);
                int scale = 6;
                int px = Math.Max(1, (int)Math.Round(PreviewTheme.Dpi(this) / 96.0));
                int shift = Math.Min(rect.Height / 10, (int)Math.Round(18 * PreviewTheme.Dpi(this) / 96.0));
                Rectangle spriteBounds = new Rectangle(rect.X, rect.Y, rect.Width, Math.Max(1, rect.Height - shift * 2));
                Rectangle drawn = LoadingArt.DrawPatchouli(bg, spriteBounds, loadingTick, scale);
                DrawLoadingLabels(bg, drawn.Bottom + 14 * px, px, dark);
            }
        }

        private void DrawLoadingLabels(Graphics bg, int top, int px, bool dark)
        {
            if (top >= loadingBuffer.Height) return;
            // TextRenderer needs a populated GDI DC to blend ClearType edges against the halo.
            Rectangle band = new Rectangle(0, top, loadingBuffer.Width, Math.Min(48 * px, loadingBuffer.Height - top));
            using (BufferedGraphics labels = BufferedGraphicsManager.Current.Allocate(bg, band))
            {
                Graphics g = labels.Graphics;
                g.ResetTransform();
                g.DrawImageUnscaled(loadingBuffer, 0, -top);
                const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                int titleBottom = 0;
                if (!string.IsNullOrEmpty(LoadingTitle))
                {
                    if (loadingTitleFont == null) loadingTitleFont = UiTheme.F(11f, FontStyle.Bold);
                    Rectangle title = new Rectangle(0, 0, band.Width, 24 * px);
                    TextRenderer.DrawText(g, LoadingTitle, loadingTitleFont, title,
                        dark ? Color.FromArgb(232, 242, 255) : PreviewTheme.InkPrimary, flags);
                    titleBottom = title.Bottom;
                }
                if (loadingStatusFont == null) loadingStatusFont = UiTheme.F(9f, FontStyle.Regular);
                TextRenderer.DrawText(g, LoadingStatus, loadingStatusFont,
                    new Rectangle(0, titleBottom + 4 * px, band.Width, 20 * px),
                    dark ? Color.FromArgb(164, 188, 214) : PreviewTheme.InkMuted, flags);
                labels.Render();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            hoveredTip=null;
            ResetMotionSampling();
            CenterView();
            LayoutControls();
            Invalidate();
        }

        public void ResetView()
        {
            // An idle animation moves the hit meshes. Restore the same fit the
            // user saw before panning, independent of the frame at reset time.
            var live = model as CubismModel;
            if (live != null && fittedPose != null && fittedPose == live.SelectedLabel &&
                fittedSize == ClientSize && !InTransition)
            {
                manualFraming = false;
                offset = fittedOffset;
                zoom = fittedZoom;
            }
            else CenterView();
            LayoutControls();
            Invalidate();
        }

        internal Action RememberFraming()
        {
            float savedZoom = zoom;
            bool savedManual = manualFraming;
            PointF savedOffset = offset;
            RectangleF savedFrame = model.TouchFrame;
            Size savedSize = ClientSize;
            return delegate
            {
                if (savedSize != ClientSize) { ResetView(); return; }
                zoom = savedZoom;
                manualFraming = savedManual;
                offset = savedOffset;
                model.TouchFrame = savedFrame;
                Invalidate();
            };
        }

        // Rasterize the translucent disc and curved four-point star once per GL context.
        private static void UploadMarker(uint texture, bool selected,int style=1)
        {
            const int size = 64;
            var format = System.Drawing.Imaging.PixelFormat.Format32bppPArgb;
            var data = new int[size * size];
            using (var bitmap = new Bitmap(size, size, format))
            {
                using (var g = Graphics.FromImage(bitmap))
                using (var fill = new SolidBrush(selected ? Color.FromArgb(108, 123, 77, 12) : Color.FromArgb(85, 15, 63, 96)))
                using (var rim = new Pen(selected ? Color.FromArgb(255, 255, 214, 113) : Color.FromArgb(218, 209, 244, 255), 3))
                using (var star = new GraphicsPath())
                using (var shade = new Pen(Color.FromArgb(100, 10, 31, 50), 3) { LineJoin = LineJoin.Round })
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillEllipse(fill, 0, 0, size, size);
                    g.DrawEllipse(rim, 2, 2, 60, 60);
                    star.AddBezier(32, 10, 35, 27, 37, 29, 52, 32);
                    star.AddBezier(52, 32, 37, 35, 35, 37, 32, 54);
                    star.AddBezier(32, 54, 29, 37, 27, 35, 12, 32);
                    star.AddBezier(12, 32, 27, 29, 29, 27, 32, 10);
                    star.CloseFigure();
                    if(style>1)
                    {
                        rim.Color=style>=5 ? Color.FromArgb(255,255,205,107) : Color.FromArgb(255,104,228,253);
                        int inset=style>=5 ? 9 : 6+style;
                        if(style>=5) g.DrawPolygon(rim,new[]{new Point(32,inset),new Point(64-inset,32),new Point(32,64-inset),new Point(inset,32)});
                        else g.DrawEllipse(rim,inset,inset,64-2*inset,64-2*inset);
                        if(style==3 || style==6) { g.TranslateTransform(32,32); g.RotateTransform(45); g.TranslateTransform(-32,-32); }
                    }
                    g.DrawPath(shade, star);
                    g.FillPath(selected ? Brushes.LemonChiffon : Brushes.White, star);
                }
                var bits = bitmap.LockBits(new Rectangle(0, 0, size, size), System.Drawing.Imaging.ImageLockMode.ReadOnly, format);
                try { Marshal.Copy(bits.Scan0, data, 0, data.Length); }
                finally { bitmap.UnlockBits(bits); }
            }
            glBindTexture(Texture2D, texture);
            glTexParameteri(Texture2D, 0x2802, 0x812F); // CLAMP_TO_EDGE
            glTexParameteri(Texture2D, 0x2803, 0x812F);
            glTexParameteri(Texture2D, 0x2800, 0x2601); // LINEAR
            glTexParameteri(Texture2D, 0x2801, 0x2601);
            glTexImage2D(Texture2D, 0, Rgba, size, size, 0, 0x80E1, UnsignedByte, data); // BGRA
        }

        private void DrawMarker(PointF? center, uint texture, float pixels,SkinTags.Tip rule=null)
        {
            if (!center.HasValue) return;
            float x = Width * .5f + offset.X + (center.Value.X - .5f) * model.Size.X * pixels;
            float y = Height * .5f + offset.Y + (center.Value.Y - .5f) * model.Size.Y * pixels;
            float rx=MarkerRadius*(rule==null?1:rule.ScaleX), ry=MarkerRadius*(rule==null?1:rule.ScaleY);
            glBindTexture(Texture2D, texture);
            glBegin(7); // QUADS
            glTexCoord2f(0, 0); glVertex2f(x - rx, y - ry);
            glTexCoord2f(1, 0); glVertex2f(x + rx, y - ry);
            glTexCoord2f(1, 1); glVertex2f(x + rx, y + ry);
            glTexCoord2f(0, 1); glVertex2f(x - rx, y + ry);
            glEnd();
        }

        internal PointF ModelPoint(Point point)
        {
            float pixels = Math.Min(Width / model.Size.X, Height / model.Size.Y) * zoom;
            return new PointF(0.5f + (point.X - Width * 0.5f - offset.X) / (pixels * model.Size.X),
                0.5f + (point.Y - Height * 0.5f - offset.Y) / (pixels * model.Size.Y));
        }

        private static float DistanceSquared(PointF a, PointF b, SizeF canvas)
        {
            float dx = (a.X - b.X) * canvas.Width, dy = (a.Y - b.Y) * canvas.Height;
            return dx * dx + dy * dy;
        }

        public TouchZone Hit(PointF point, bool drag)
        {
            if (InTransition) return null;
            float pixels = Math.Min(Width / model.Size.X, Height / model.Size.Y) * zoom;
            var direct=TipHit(point,pixels,drag);
            if(direct!=null) return direct;
            var canvas = new SizeF(pixels * model.Size.X, pixels * model.Size.Y);
            var selected = ShowZones ? (TimedTarget ?? SelectedZone) : null;
            float radius = drag ? MarkerRadius : ClickRadius;
            // Hiding the overlay must not collapse two separated targets back
            // onto a shared mesh center. Keep the raw areas as a fallback.
            if (markerPositions.Count != 0)
            {
                var marker = Profile.Hit(model, point, drag, selected, canvas, radius, markerPositions);
                if (marker != null)
                {
                    if (ShowZones) return marker;
                    // Without the overlay a user can also aim at the actual
                    // artwork. Prefer the nearer target, respecting pixel rounding.
                    PointF placed;
                    if (!markerPositions.TryGetValue(marker, out placed)) return marker;
                    float distance = DistanceSquared(point, placed, canvas);
                    if (distance <= 1) return marker;
                    var source = Profile.Hit(model, point, drag, selected, canvas, radius);
                    if (source != null && source != marker &&
                        DistanceSquared(point, source.Center(model).Value, canvas) < distance) return source;
                    return marker;
                }
                // With visible markers only the displayed centers get extra room.
                // Keep the old source fallback for coincident mesh bindings.
                if (ShowZones) radius = MarkerRadius;
            }
            return Profile.Hit(model, point, drag, selected, canvas, radius);
        }

        protected override void WndProc(ref Message m)
        {
            // WinForms releases capture after any button-up, even if the
            // OnMouseUp handler ignored it. Keep the initiating button in charge.
            if (GestureActive)
            {
                const int LeftDown = 0x201, LeftDouble = 0x203, RightDown = 0x204, RightDouble = 0x206;
                const int MiddleDown = 0x207, MiddleDouble = 0x209, ExtraDown = 0x20B, ExtraDouble = 0x20D;
                if ((m.Msg >= LeftDown && m.Msg <= LeftDouble && gestureButton != MouseButtons.Left) ||
                    (m.Msg >= RightDown && m.Msg <= RightDouble && gestureButton != MouseButtons.Right) ||
                    (m.Msg >= MiddleDown && m.Msg <= MiddleDouble) || (m.Msg >= ExtraDown && m.Msg <= ExtraDouble))
                    return;
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            hoveredTip=null;
            Focus();
            if (!ready || Profile == null || GestureActive ||
                (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right)) return;
            if (UserInput != null) UserInput();
            gestureButton = e.Button;
            panning = e.Button == MouseButtons.Right || (Profile.DisableTouch && !Editing);
            tracking = !panning;
            moved = false;
            anchor = pressed = e.Location;
            pressedZone = tracking && !Editing ? Hit(ModelPoint(pressed), false) : null;
            HoldStep = 0;
            HoldClock.Reset();
            if (pressedZone != null) HoldClock.Start();
            dragZone = tracking && !Editing ? Hit(ModelPoint(pressed), true) : null;
            if (tracking && !Editing && pressedZone == null && dragZone == null)
            {
                tracking = false;
                panning = true;
            }
            Capture = true;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoveredTip=null;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!Capture)
            {
                TouchZone tip=null;
                if(ShowZones && ready && !Editing && !InTransition && Profile!=null && !Profile.DisableTouch && Width>0 && Height>0)
                {
                    var point=ModelPoint(e.Location);
                    tip=Hit(point,false) ?? Hit(point,true);
                    if(!TipVisible(tip)) tip=null;
                }
                if(hoveredTip!=tip) { hoveredTip=tip; Invalidate(); }
                return;
            }
            if (tracking && !moved)
            {
                if (!PastThreshold(e.Location) || HoldStep > 0) return;
                if (!Editing)
                {
                    bool draggable = dragZone != null && (CanDragZone == null ?
                        !string.IsNullOrEmpty(dragZone.Drag) : CanDragZone(dragZone));
                    if (!draggable)
                    {
                        HoldClock.Reset();
                        tracking = false;
                        panning = true;
                    }
                }
            }
            if (panning)
            {
                if (Immersive && gestureButton == MouseButtons.Right && !moved &&
                    Math.Abs(e.X - pressed.X) < 5 && Math.Abs(e.Y - pressed.Y) < 5) return;
                moved = true;
                manualFraming = true;
                offset.X += e.X - anchor.X;
                offset.Y += e.Y - anchor.Y;
                anchor = e.Location;
                Invalidate();
                return;
            }
            if (!tracking) return;
            // Once a hold fires, keep capture until release, even with pointer drift.
            if (HoldStep > 0) return;
            moved = true;
            PointF a = ModelPoint(pressed), b = ModelPoint(e.Location);
            if (Editing)
            {
                outline = RectangleF.FromLTRB(Math.Min(a.X,b.X), Math.Min(a.Y,b.Y), Math.Max(a.X,b.X), Math.Max(a.Y,b.Y));
                Invalidate();
            }
            else if (Dragged != null) Dragged(dragZone, a, b, false);
        }

        internal bool PastThreshold(Point location)
        {
            int threshold=Editing ? 5 : DragThreshold;
            return Math.Abs(location.X-pressed.X)>=threshold || Math.Abs(location.Y-pressed.Y)>=threshold;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!GestureActive || e.Button != gestureButton) return;
            bool menu = Immersive && panning && !moved && e.Button == MouseButtons.Right &&
                Math.Abs(e.X-pressed.X)<5 && Math.Abs(e.Y-pressed.Y)<5;
            try
            {
                if (UserInput != null) UserInput();
                if (tracking && e.Button == MouseButtons.Left) FinishGesture(e.Location);
            }
            finally
            {
                // A failed action must not keep capture or suppress future gestures.
                CancelGesture();
            }
            if (menu && MenuRequested != null) MenuRequested(e.Location);
        }

        internal void CancelPendingTap()
        {
            if (!tracking || moved || Editing) return;
            CancelGesture();
        }

        internal void CancelGesture()
        {
            HoldStep = 0;
            HoldClock.Reset();
            tracking = panning = moved = false;
            gestureButton = MouseButtons.None;
            pressedZone = dragZone = null;
            outline = RectangleF.Empty;
            if (Capture) Capture = false;
            Invalidate();
        }

        private void FinishGesture(Point point)
        {
            // Clear state before callbacks, which can throw or replace the model.
            var zone = pressedZone;
            var drag = dragZone;
            var box = outline;
            tracking = false;
            pressedZone = dragZone = null;
            outline = RectangleF.Empty;
            if (Editing)
            {
                Invalidate();
                if (box.Width > 0.005f && box.Height > 0.005f && BoxDrawn != null) BoxDrawn(box);
            }
            else if (HoldStep > 0 && zone != null && HoldReleased != null) HoldReleased(zone);
            else if (moved && Dragged != null) Dragged(drag, ModelPoint(pressed), ModelPoint(point), true);
            // Keep the target selected on press. Only pointer movement counts
            // towards the drag threshold, not the animation beneath the pointer.
            else if (HoldStep == 0 && !moved && Tapped != null && zone != null && !InTransition &&
                Profile != null && !Profile.DisableTouch && Profile.Zones.Contains(zone) &&
                !PastThreshold(point) &&
                zone.Center(model).HasValue)
                Tapped(zone);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture) return;
            try
            {
                if (tracking && (moved || HoldStep > 0) && !Editing && ready) FinishGesture(PointToClient(MousePosition));
            }
            finally { CancelGesture(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            hoveredTip=null;
            if (!ready || GestureActive) return;
            if (UserInput != null) UserInput();
            manualFraming = true;
            float next = Math.Min(32, Math.Max(0.15f, zoom * (float)Math.Pow(1.12, e.Delta / 120.0)));
            float ratio = next / zoom;
            offset.X = offset.X * ratio + (e.X - Width * 0.5f) * (1 - ratio);
            offset.Y = offset.Y * ratio + (e.Y - Height * 0.5f) * (1 - ratio);
            zoom = next;
            Invalidate();
        }

        internal void ZoomBy(float factor)
        {
            if (!ready || GestureActive || factor <= 0) return;
            if (UserInput != null) UserInput();
            manualFraming = true;
            float next = Math.Min(32, Math.Max(.15f, zoom * factor));
            float ratio = next / zoom;
            offset.X *= ratio;
            offset.Y *= ratio;
            zoom = next;
            Invalidate();
        }
    }
}


