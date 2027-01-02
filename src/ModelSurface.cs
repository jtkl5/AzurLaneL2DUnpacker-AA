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
            if(Tips==null || EditMode || SelectedZone!=null || zone==null || zone.ManualClick || zone.ManualDrag || string.IsNullOrEmpty(zone.Drawable)) return null;
            return Tips.TryGetValue(zone.Drawable,out value) ? value : null;
        }
        internal bool TipVisible(TouchZone zone)
        {
            if(zone==null || zone.Inactive || (!ShowZones && !EditMode)) return false;
            var rule=Rule(zone);
            var live=model as CubismModel;
            if(rule!=null && live!=null) return rule.Visible(live.SelectedLabel,InTransition);
            return !InTransition && (EditMode || SelectedZone!=null || Tips==null || Tips.Count==0 || zone.ManualClick || zone.ManualDrag || string.IsNullOrEmpty(zone.Drawable));
        }
        private PointF? TipCenter(TouchZone zone, float pixels)
        {
            PointF p;
            return drawnCenters.TryGetValue(zone, out p) ? (PointF?)p : null;
        }

        private TouchZone hoveredTip;
        private string tipText;
        private Size bubbleSize;
        private int bubbleDpi, bubbleWidth;
        internal PointF? PointerGaze
        {
            get { return FollowPointer ? GazeAt(PointToClient(Cursor.Position)) : null; }
        }
        internal PointF? GazeAt(Point pos)
        {
            if(!FollowPointer || Capture || GestureActive || EditMode || InTransition || Width<1 || Height<1 || !ClientRectangle.Contains(pos)) return null;
            var p=ModelPoint(pos);
            return new PointF(Math.Max(-1,Math.Min(1,(p.X-.5f)*2)),Math.Max(-1,Math.Min(1,(.5f-p.Y)*2)));
        }
        private bool transitioning;
        public bool InTransition
        {
            get { return transitioning; }
            set { transitioning=value; if(value) hoveredTip=null; }
        }
        public bool EditMode;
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
        private bool consumedOnDown, suppressClick;
        private PointF pressPoint;
        private float pressPixels;
        internal event Action<TouchZone> DragCancelled;
        internal Action<TouchZone> PointerDownZone;
        public event Action<TouchZone, PointF, PointF, bool> Dragged;
        public event Action<PointF> PointMoved;
        public event Action<TouchZone> PointSelected;
        private Point pressed;
        internal int DragThreshold = 10;
        private bool panning, tracking, moved;
        private MouseButtons gestureButton;
        internal bool GestureActive { get { return tracking || panning; } }
        internal TouchZone HeldZone { get { return tracking && !moved && !consumedOnDown && !EditMode ? pressedZone : null; } }
        private int holdStep;
        internal int HoldStep
        {
            get { return holdStep; }
            set { holdStep = value; if (value > 0) suppressClick = true; }
        }
        internal readonly System.Diagnostics.Stopwatch HoldClock = new System.Diagnostics.Stopwatch();
        internal event Action UserInput;
        private PointF? movingCenter;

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
        // Edit selection uses the rendered centers. Normal gestures use the model geometry.
        private readonly Dictionary<TouchZone, PointF> drawnCenters = new Dictionary<TouchZone, PointF>();
        private readonly System.Diagnostics.Stopwatch cameraClock = System.Diagnostics.Stopwatch.StartNew();
        private PointF targetOffset;
        private float targetZoom = 1;
        private bool manualFraming;
        private string fittedPose;
        private string measuredPose;
        private RectangleF? idleSpan;
        private Size fittedSize;
        private PointF fittedOffset;
        private float fittedZoom;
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
            drawnCenters.Clear();
            BaseView(out zoom, out offset);
            SyncCamera();
        }

        private void BaseView(out float scale, out PointF shift)
        {
            // The initial silhouette is a single frame. Allow room for motion
            // on both sides of a transparent Live2D figure.
            float pixels = model.IsolatedFigure
                ? Math.Min(Width / scene.Width, Height / scene.Height) * (model is CubismModel ? .88f : .96f)
                : Math.Max(Width / scene.Width, Height / scene.Height) * 1.025f;
            // Rotated backgrounds may look like a cutout to the alpha probe.
            // Frame the foreground only when the whole character is tiny.
            RectangleF torso, face;
            if (model is LayeredPainting && model.IsolatedFigure &&
                model.TryTouchBounds("TouchBody", out torso) && model.TryTouchBounds("TouchHead", out face))
            {
                var actor = RectangleF.Union(torso, face);
                float span = Math.Max(actor.Width * model.Size.X, actor.Height * model.Size.Y);
                if (span > 0 && span * pixels < Height * .32f)
                    pixels = Math.Min(pixels * 3f, Height * .45f / span);
            }
            scale = pixels / Math.Min(Width / model.Size.X, Height / model.Size.Y);
            shift = new PointF((model.Size.X * .5f - scene.X - scene.Width * .5f) * pixels,
                (model.Size.Y * .5f - scene.Y - scene.Height * .5f) * pixels);
            // Keep the head in frame when a wide viewport crops a painted background.
            RectangleF head;
            if (model is LayeredPainting && !model.IsolatedFigure && model.TryTouchBounds("TouchHead", out head))
            {
                float top = (head.Top * model.Size.Y - scene.Y) * pixels;
                float crop = Math.Max(0, (scene.Height * pixels - Height) * .5f);
                shift.Y += Math.Min(crop, Math.Max(0, crop - top + MarkerRadius));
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
            model.TouchFrame = new RectangleF(.5f - (.5f + shift.X / Width) * w,
                .5f - (.5f + shift.Y / Height) * h, w, h);
        }

        internal void TargetsChanged()
        {
            measuredPose = null;
            drawnCenters.Clear();
        }

        private void SyncCamera()
        {
            targetOffset = offset;
            targetZoom = zoom;
            cameraClock.Restart();
        }

        private void EaseCamera(double dt)
        {
            if (manualFraming || EditMode || GestureActive) return;
            float k = (float)(1 - Math.Exp(-12 * dt));
            offset.X += (targetOffset.X - offset.X) * k;
            offset.Y += (targetOffset.Y - offset.Y) * k;
            zoom += (targetZoom - zoom) * k;
        }

        private void LayoutControls()
        {
            if (model == null || Profile == null || InTransition || scene.IsEmpty || Width < 64 || Height < 64 ||
                manualFraming || EditMode || GestureActive) return;
            var live = model as CubismModel;
            string pose = live == null ? null : live.SelectedLabel;
            if (model.SpineEngine != null) pose = model.SpineEngine.CurrentIdle;
            if (live != null && (string.IsNullOrEmpty(pose) || !CubismModel.IsIdle(pose))) return;
            if (fittedSize == ClientSize && fittedPose == pose) return;
            float left = float.MaxValue, right = float.MinValue, top = left, bottom = right;
            foreach (var zone in Profile.Zones)
            {
                var center = zone.Center(model);
                if (!center.HasValue) continue;
                float x = (center.Value.X - .5f) * model.Size.X;
                float y = (center.Value.Y - .5f) * model.Size.Y;
                left = Math.Min(left, x); right = Math.Max(right, x);
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
            }
            float unit = Math.Min(Width / model.Size.X, Height / model.Size.Y);
            BaseView(out targetZoom, out targetOffset);
            float pixels = unit * targetZoom;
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
            if (left <= right)
            {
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
                    targetOffset = new PointF(targetOffset.X * limit / pixels, targetOffset.Y * limit / pixels);
                    pixels = limit;
                    targetZoom = pixels / unit;
                }
                targetOffset.X = FitAxis(targetOffset.X, Width, left * pixels, right * pixels, padX);
                targetOffset.Y = Math.Max(-Height * .5f + padY - top * pixels,
                    Math.Min(targetOffset.Y, Height * .5f - padBottom - bottom * pixels));
            }
            fittedPose = pose;
            fittedSize = ClientSize;
            fittedOffset = targetOffset;
            fittedZoom = targetZoom;
        }

        private RectangleF VisibleCanvas(float padX, float padY, float pixels)
        {
            float w = pixels * model.Size.X, h = pixels * model.Size.Y;
            return new RectangleF(.5f + (padX - Width/2f - offset.X)/w,
                .5f + (padY - Height/2f - offset.Y)/h, (Width-2*padX)/w, (Height-2*padY)/h);
        }

        private PointF? MarkerCenter(TouchZone zone)
        {
            float pixels = Math.Min(Width/model.Size.X, Height/model.Size.Y) * zoom;
            if (pixels <= 0) return null;
            var anchor = VisibleMarker(zone, pixels, null, MarkerRadius);
            if (!anchor.HasValue || OwnsMarker(zone, anchor.Value)) return anchor;
            // Queries outside DrawZones must also find an exposed point, independent of render offsets.
            var hits = CandidatesAt(anchor.Value);
            var owner = hits.ClickZone ?? hits.DragZone;
            if (owner == null) return anchor;
            var box = RectangleF.Intersect(VisibleCanvas(0, 0, pixels), zone.Bounds(model));
            var cover = owner.Bounds(model);
            float best = 0;
            foreach (var slice in new[] {
                RectangleF.FromLTRB(box.Left, box.Top, cover.Left, box.Bottom),
                RectangleF.FromLTRB(cover.Right, box.Top, box.Right, box.Bottom),
                RectangleF.FromLTRB(box.Left, box.Top, box.Right, cover.Top),
                RectangleF.FromLTRB(box.Left, cover.Bottom, box.Right, box.Bottom) })
            {
                if (slice.Width <= 0 || slice.Height <= 0 || slice.Width*slice.Height <= best) continue;
                PointF exposed;
                if (!HitDetection.TryVisibleAnchor(model, zone, slice, out exposed) || !OwnsMarker(zone, exposed)) continue;
                anchor = exposed;
                best = slice.Width*slice.Height;
            }
            return anchor;
        }

        private PointF? VisibleMarker(TouchZone zone, float pixels, SkinTags.Tip rule, float radius)
        {
            float padX = radius*(rule == null ? 1 : rule.ScaleX) + 3;
            float padY = radius*(rule == null ? 1 : rule.ScaleY) + 3;
            var view = VisibleCanvas(padX, padY, pixels);
            PointF p;
            if (!HitDetection.TryVisibleAnchor(model, zone, view, out p))
            {
                view = VisibleCanvas(0, 0, pixels);
                if (!HitDetection.TryVisibleAnchor(model, zone, view, out p)) return null;
            }
            return p;
        }

        private bool OwnsMarker(TouchZone zone, PointF point)
        {
            if (EditMode || InTransition || Profile == null || Profile.DisableTouch) return true;
            var hits = CandidatesAt(point);
            return hits.ClickZone == zone || hits.DragZone == zone;
        }

        private bool Crowded(PointF p, float pixels, float gap)
        {
            foreach (var other in drawnCenters.Values)
            {
                float x = (p.X-other.X)*model.Size.X*pixels;
                float y = (p.Y-other.Y)*model.Size.Y*pixels;
                if (x*x+y*y < gap*gap) return true;
            }
            return false;
        }

        private void PlaceMarker(TouchZone zone, float pixels, SkinTags.Tip rule)
        {
            LayoutMarker(zone, pixels, rule, MarkerRadius, PreviewTheme.Dpi(this)/96f);
        }

        private sealed class MarkerHistory
        {
            internal PointF Center, Candidate, Direction;
            internal int Pending, Missing;
        }
        private readonly Dictionary<TouchZone, MarkerHistory> history = new Dictionary<TouchZone, MarkerHistory>();
        private int historyRevision;

        private void LayoutMarker(TouchZone zone, float pixels, SkinTags.Tip rule, float radius, float unit)
        {
            float gap = 2f*radius + 4f*unit;
            var anchor = VisibleMarker(zone, pixels, rule, radius);
            MarkerHistory previous = null;
            if (model.SpineEngine != null)
            {
                if (GestureActive || EditMode || historyRevision != model.PoseRevision)
                {
                    history.Clear();
                    historyRevision = model.PoseRevision;
                }
                if (!GestureActive && !EditMode && !zone.Inactive)
                {
                    if (history.TryGetValue(zone, out previous))
                    {
                        if (!anchor.HasValue && ++previous.Missing <= 2) anchor = previous.Center;
                        else if (anchor.HasValue)
                        {
                            previous.Missing = 0;
                            float x = anchor.Value.X - previous.Center.X, y = anchor.Value.Y - previous.Center.Y;
                            double distance = Math.Sqrt(x*x + y*y);
                            if (distance > .08)
                            {
                                if (Math.Abs(anchor.Value.X - previous.Candidate.X) + Math.Abs(anchor.Value.Y - previous.Candidate.Y) > .02)
                                    previous.Pending = 0;
                                previous.Candidate = anchor.Value;
                                if (++previous.Pending < 3) x = y = 0;
                            }
                            else previous.Pending = 0;
                            float gain = distance <= .004 ? 1 : (float)Math.Min(.42, .016 / distance);
                            anchor = previous.Center = new PointF(previous.Center.X + x*gain, previous.Center.Y + y*gain);
                        }
                    }
                    else if (anchor.HasValue) history[zone] = previous = new MarkerHistory { Center = anchor.Value };
                }
            }
            if (!anchor.HasValue) return;
            PointF p = anchor.Value;
            var view = VisibleCanvas(radius*(rule == null ? 1 : rule.ScaleX) + 3,
                radius*(rule == null ? 1 : rule.ScaleY) + 3, pixels);
            float w = pixels*model.Size.X, h = pixels*model.Size.Y;
            double area;
            if (rule != null)
            {
                var shifted = new PointF(p.X + rule.X*unit/w, p.Y - rule.Y*unit/h);
                if (view.Contains(shifted) && HitDetection.Contains(model, zone, shifted, out area)) p = shifted;
            }
            if (previous != null && !previous.Direction.IsEmpty && Crowded(p, pixels, gap + 3*unit))
            {
                var held = new PointF(p.X + previous.Direction.X*gap/w, p.Y + previous.Direction.Y*gap/h);
                if (view.Contains(held) && !Crowded(held, pixels, gap))
                {
                    drawnCenters[zone] = held;
                    return;
                }
            }
            if (Crowded(p, pixels, gap) || !OwnsMarker(zone, p))
            {
                var box = RectangleF.Intersect(view, zone.Bounds(model));
                float best = float.PositiveInfinity;
                PointF chosen = p;
                Action<PointF, bool> consider = (test, precise) => {
                    float dx = (test.X-p.X)*w, dy = (test.Y-p.Y)*h;
                    float distance = dx*dx + dy*dy;
                    if (distance >= best || !view.Contains(test) || Crowded(test, pixels, gap)) return;
                    double weight;
                    if (precise && (!box.Contains(test) || !HitDetection.Contains(model, zone, test, out weight)
                        || !OwnsMarker(zone, test))) return;
                    chosen = test;
                    best = distance;
                };
                Action<float, bool> ring = (distance, precise) => {
                    for (int i = 0; i < 16; ++i)
                    {
                        double angle = i*Math.PI/8;
                        consider(new PointF(p.X + (float)(distance*Math.Cos(angle))/w,
                            p.Y + (float)(distance*Math.Sin(angle))/h), precise);
                    }
                };
                ring(gap, true);
                ring(gap*1.35f, true);
                ring(gap*1.75f, true);
                for (int i = 0; i < 5; ++i)
                    for (int j = 0; j < 5; ++j)
                        consider(new PointF(box.Left + box.Width*(i+.5f)/5, box.Top + box.Height*(j+.5f)/5), true);
                if (float.IsInfinity(best) && !Crowded(p, pixels, gap)) best = 0;
                for (float d = gap+.01f; float.IsInfinity(best) && d <= Width+Height; d += gap)
                    ring(d, false);
                if (float.IsInfinity(best)) return;
                if (previous != null) previous.Direction = new PointF((chosen.X-p.X)*w/gap, (chosen.Y-p.Y)*h/gap);
                p = chosen;
            }
            drawnCenters[zone] = p;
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
            double elapsed = cameraClock.Elapsed.TotalSeconds;
            cameraClock.Restart();
            LayoutControls();
            EaseCamera(Math.Min(elapsed, .05));
            float pixels = Math.Min(Width / model.Size.X, Height / model.Size.Y) * zoom;
            DrawScene(Width, Height, pixels, offset, false);
            if (Immersive && Width >= 128 && Height >= 72) DrawHarbor();
            if ((ShowZones || EditMode) && Profile != null && (!InTransition || (Tips!=null && Tips.Count>0))) DrawZones(pixels);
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
            drawnCenters.Clear();
            if (!EditMode && TimedTarget != null && !InTransition)
            {
                DrawMarker(MarkerCenter(TimedTarget), markers[1], pixels);
                return;
            }
            foreach (var zone in Profile.Zones)
            {
                if (!TipVisible(zone) || (movingCenter.HasValue && zone == SelectedZone)) continue;
                var rule = Rule(zone);
                var capability = InteractionProfile.Capability(model, zone);
                if (capability == ZoneCapability.None && !EditMode && zone != SelectedZone) continue;
                int style = zone == SelectedZone ? 1 : MarkerStyle(capability);
                PlaceMarker(zone, pixels, rule);
                DrawMarker(TipCenter(zone, pixels), markers[style], pixels, rule);
            }
            if (movingCenter.HasValue && SelectedZone != null)
            {
                drawnCenters[SelectedZone] = movingCenter.Value;
                DrawMarker(movingCenter, markers[1], pixels);
            }
            if(hoveredTip!=null && !Capture && !EditMode && TipVisible(hoveredTip) && Profile.Zones.Contains(hoveredTip))
                DrawTip(hoveredTip,pixels);
        }

        private static int MarkerStyle(ZoneCapability capability)
        {
            switch (capability)
            {
                case ZoneCapability.DragVertical: return 3;
                case ZoneCapability.DragHorizontal: return 4;
                case ZoneCapability.DragFree: return 5;
                case ZoneCapability.Hold: return 6;
                case ZoneCapability.ClickAndDrag: return 7;
                default: return 0;
            }
        }

        private static string GestureName(ZoneCapability capability)
        {
            switch (capability)
            {
                case ZoneCapability.DragVertical: return "上下滑动";
                case ZoneCapability.DragHorizontal: return "左右滑动";
                case ZoneCapability.DragFree: return "自由拖动";
                case ZoneCapability.Hold: return "长按";
                case ZoneCapability.ClickAndDrag: return "点击 / 滑动";
                default: return "点击";
            }
        }

        private void DrawTip(TouchZone zone, float pixels)
        {
            var center = TipCenter(zone, pixels);
            if (!center.HasValue || Width < 90 || Height < 55) return;
            string name = zone.Name ?? zone.Drawable ?? "互动";
            if (zone.IsDrag() && name == "互动 " + zone.Drawable.Substring(9))
                name = "拖动 " + zone.Drawable.Substring(9);
            string label = name + " · " + GestureName(InteractionProfile.Capability(model, zone));
            int dpi = PreviewTheme.Dpi(this);
            if (tipText != label || bubbleWidth != Width || bubbleDpi != dpi)
            {
                tipText = label;
                bubbleWidth = Width;
                bubbleDpi = dpi;
                int pad = 8 * dpi / 96;
                using (var font = new Font("Microsoft YaHei UI", 13f*dpi/96f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var probe = new Bitmap(1, 1))
                using (var measure = Graphics.FromImage(probe))
                using (var format = new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center })
                {
                    var text = measure.MeasureString(label, font, Width - 2*pad, format);
                    bubbleSize = new Size(Math.Min(Width, (int)Math.Ceiling(text.Width)+2*pad), (int)Math.Ceiling(text.Height)+2*pad);
                    using (var bmp = new Bitmap(bubbleSize.Width, bubbleSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                    {
                        using (var graphics = Graphics.FromImage(bmp))
                        {
                            graphics.Clear(Color.FromArgb(237, 15, 39, 70));
                            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                            graphics.DrawString(label, font, Brushes.White, new RectangleF(0, 0, bmp.Width, bmp.Height), format);
                        }
                        UploadOverlay(markers[2], bmp);
                    }
                }
            }
            int x=(int)(Width*.5f+offset.X+(center.Value.X-.5f)*model.Size.X*pixels);
            int y=(int)(Height*.5f+offset.Y+(center.Value.Y-.5f)*model.Size.Y*pixels);
            var rule = Rule(zone);
            int gap = (int)Math.Ceiling(MarkerRadius * (rule == null ? 1 : rule.ScaleY) + 5*dpi/96f);
            int top=y-bubbleSize.Height-gap;
            DrawOverlay(markers[2],Math.Max(0,Math.Min(Width-bubbleSize.Width,x-bubbleSize.Width/2)),
                Math.Max(0,Math.Min(Height-bubbleSize.Height,top<0?y+gap:top)),bubbleSize);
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
            if (!GestureActive && !manualFraming && !EditMode) CenterView();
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
                SyncCamera();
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
                SyncCamera();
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
                using (var fill = new SolidBrush(selected ? Color.FromArgb(108, 123, 77, 12) : Color.FromArgb(203, 13, 53, 83)))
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
                    if (style == 1 || style == 5)
                    {
                        if (style == 5)
                        {
                            rim.Color = Color.FromArgb(255, 216, 95);
                            rim.Width = 6;
                            rim.StartCap = rim.EndCap = LineCap.Round;
                            g.DrawArc(rim, 14, 14, 36, 36, -90, 285);
                            g.FillEllipse(Brushes.White, 26, 26, 12, 12);
                        }
                        else
                        {
                            g.DrawPath(shade, star);
                            g.FillPath(selected ? Brushes.LemonChiffon : Brushes.White, star);
                        }
                    }
                    else
                    {
                        rim.Width = 5;
                        rim.LineJoin = LineJoin.Round;
                        rim.StartCap = rim.EndCap = LineCap.Round;
                        rim.Color = Color.FromArgb(124, 241, 255);
                        g.TranslateTransform(32, 32);
                        if (style == 3 || style == 6) g.RotateTransform(90);
                        int directions = style == 4 ? 4 : 2;
                        for (int i = 0; i < directions; i++)
                        {
                            g.DrawLines(rim, new[] { new Point(-9,-11), new Point(0,-20), new Point(9,-11) });
                            if (style != 6) g.DrawLine(rim, 0, -18, 0, 0);
                            g.RotateTransform(360f/directions);
                        }
                        if (style == 6)
                        {
                            g.ResetTransform();
                            g.TranslateTransform(16, 16);
                            g.ScaleTransform(.5f,.5f);
                            g.FillPath(Brushes.White, star);
                        }
                    }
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

        private InteractionProfile.Candidates CandidatesAt(PointF point)
        {
            if (InTransition || Profile == null || Profile.DisableTouch) return new InteractionProfile.Candidates();
            return Profile.HitCandidates(model, point, TimedTarget);
        }

        public TouchZone Hit(PointF point, bool drag)
        {
            var candidates = CandidatesAt(point);
            // Legacy callers use Hit(false) to inspect a visible target, including
            // movement-only controls. Actual presses always use both channels above.
            return drag ? candidates.DragZone : candidates.ClickZone ?? candidates.DragZone;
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

        private TouchZone EditTarget(PointF point)
        {
            TouchZone nearest = null;
            float best = MarkerRadius * MarkerRadius;
            foreach (var pair in drawnCenters)
            {
                if (pair.Key.Inactive || !Profile.Zones.Contains(pair.Key)) continue;
                float dx = (pair.Value.X - point.X) * model.Size.X * pressPixels;
                float dy = (pair.Value.Y - point.Y) * model.Size.Y * pressPixels;
                float distance = dx*dx + dy*dy;
                if (distance > best) continue;
                nearest = pair.Key;
                best = distance;
            }
            if (nearest != null) return nearest;
            foreach (var zone in Profile.Zones)
                if (!zone.Inactive && zone.Bounds(model).Contains(point)) return zone;
            return null;
        }

        private void PreviewMove(Point location)
        {
            if (SelectedZone == null) return;
            var box = SelectedZone.CenteredBox(model, ModelPoint(location));
            if (box.IsEmpty) return;
            movingCenter = new PointF(box.X + box.Width/2, box.Y + box.Height/2);
            Invalidate();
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
            panning = e.Button == MouseButtons.Right || (Profile.DisableTouch && !EditMode);
            tracking = !panning;
            moved = false;
            anchor = pressed = e.Location;
            consumedOnDown = suppressClick = false;
            pressPixels = Math.Min(Width / model.Size.X, Height / model.Size.Y) * zoom;
            pressPoint = ModelPoint(pressed);
            if (EditMode)
            {
                HoldStep = 0;
                HoldClock.Reset();
                pressedZone = dragZone = null;
                if (tracking)
                {
                    var target = Editing ? SelectedZone : EditTarget(pressPoint);
                    if (target == null) { tracking = false; panning = true; }
                    else if (Editing) PreviewMove(pressed);
                    else if (PointSelected != null) PointSelected(target);
                }
                Capture = true;
                return;
            }
            var candidates = tracking ? CandidatesAt(pressPoint) : new InteractionProfile.Candidates();
            pressedZone = candidates.ClickZone;
            dragZone = candidates.DragZone;
            HoldStep = 0;
            HoldClock.Reset();
            if (pressedZone != null) HoldClock.Start();
            if (tracking && pressedZone == null && dragZone == null)
            {
                tracking = false;
                panning = true;
            }
            Capture = true;
            var live = model as CubismModel;
            if (pressedZone != null && PointerDownZone != null && live != null && live.Engine.OnPointerDown(pressedZone))
            {
                consumedOnDown = true;
                HoldClock.Reset();
                PointerDownZone(pressedZone);
            }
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
                if(ShowZones && ready && !EditMode && !InTransition && Profile!=null && !Profile.DisableTouch && Width>0 && Height>0)
                {
                    var point=ModelPoint(e.Location);
                    var hits = CandidatesAt(point);
                    tip = hits.ClickZone ?? hits.DragZone;
                    if(!TipVisible(tip)) tip=null;
                }
                if(hoveredTip!=tip) { hoveredTip=tip; Invalidate(); }
                return;
            }
            if (EditMode && tracking)
            {
                moved |= PastThreshold(e.Location);
                if (Editing || moved) PreviewMove(e.Location);
                return;
            }
            if (tracking && !moved)
            {
                if (!PastThreshold(e.Location) || HoldStep > 0) return;
                if (dragZone == null)
                {
                    HoldClock.Reset();
                    tracking = false;
                    panning = true;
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
                SyncCamera();
                anchor = e.Location;
                Invalidate();
                return;
            }
            if (!tracking) return;
            // Once a hold fires, keep capture until release, even with pointer drift.
            if (HoldStep > 0) return;
            moved = true;
            if (Dragged != null) Dragged(dragZone, pressPoint, GesturePoint(e.Location), false);
        }

        private PointF GesturePoint(Point point)
        {
            // The rule engine multiplies these deltas by Size * refPixels.
            // Pin the denominator at press time, even during a DPI/size change.
            return new PointF(pressPoint.X + (point.X-pressed.X)/(pressPixels*model.Size.X),
                pressPoint.Y + (point.Y-pressed.Y)/(pressPixels*model.Size.Y));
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
            if (!tracking || moved || EditMode || consumedOnDown) return;
            CancelGesture();
        }

        internal void CancelGesture()
        {
            var interrupted = tracking && moved && !EditMode ? dragZone : null;
            HoldStep = 0;
            HoldClock.Reset();
            tracking = panning = moved = false;
            gestureButton = MouseButtons.None;
            pressedZone = dragZone = null;
            movingCenter = null;
            if (Capture) Capture = false;
            if (interrupted != null && DragCancelled != null) DragCancelled(interrupted);
            Invalidate();
        }

        private void FinishGesture(Point point)
        {
            // Clear state before callbacks, which can throw or replace the model.
            var zone = pressedZone;
            var drag = dragZone;
            tracking = false;
            pressedZone = dragZone = null;
            movingCenter = null;
            if (EditMode)
            {
                if ((Editing || moved || PastThreshold(point)) && PointMoved != null) PointMoved(ModelPoint(point));
            }
            else if (HoldStep > 0 && zone != null && HoldReleased != null) HoldReleased(zone);
            else if (moved && Dragged != null) Dragged(drag, pressPoint, GesturePoint(point), true);
            // Keep the target selected on press. Only pointer movement counts
            // towards the drag threshold, not the animation beneath the pointer.
            else if (!consumedOnDown && !suppressClick && HoldStep == 0 && !moved && Tapped != null && zone != null && !InTransition &&
                Profile != null && !Profile.DisableTouch && Profile.Zones.Contains(zone) &&
                !PastThreshold(point) && !zone.Inactive && !zone.Bounds(model).IsEmpty)
                Tapped(zone);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && GestureActive) CancelGesture();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            if (GestureActive) CancelGesture();
            base.OnLostFocus(e);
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
            SyncCamera();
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
            SyncCamera();
            Invalidate();
        }
    }
}


