using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    internal sealed class PaintingPreview : Form
    {
        private sealed class Stage : Panel
        {
            public Stage() { DoubleBuffered = true; ResizeRedraw = true; }
        }

        private readonly Stage canvas = new Stage { Dock=DockStyle.Fill, BackColor=PreviewTheme.StageLight };
        private readonly FlowLayoutPanel bar = new FlowLayoutPanel { Dock=DockStyle.Top, WrapContents=true, AutoScroll=false };
        private readonly Panel bottom = new Panel { Dock=DockStyle.Bottom };
        private readonly Panel drawer = new Panel { Dock=DockStyle.Right, BackColor=PreviewTheme.DrawerBg, Visible=false };
        private readonly FlowLayoutPanel faces = new FlowLayoutPanel { Dock=DockStyle.Top, AutoScroll=true };
        private readonly ListBox library = new ListBox { Dock=DockStyle.Fill, BorderStyle=BorderStyle.None,
            DrawMode=DrawMode.OwnerDrawFixed, IntegralHeight=false };
        private readonly Label subtitle = Caption("", DockStyle.Fill);
        private readonly Label status = Caption("", DockStyle.Left);
        private readonly Label zoomLabel = Caption("", DockStyle.Right);
        private readonly TogglePill touch = Pill("触摸",true), markers = Pill("触点",true), automatic = Pill("自动",false),
            sound = Pill("语音",true), breath = Pill("呼吸",true);
        private readonly DrawerButton voiceTab = new DrawerButton("语音"), editTab = new DrawerButton("触点编辑");
        private readonly DrawerButton movePoint = new DrawerButton("移动触点",true), restore = new DrawerButton("恢复默认");
        private readonly ComboBox spots = new LightComboBox { Font=UiTheme.F(9,FontStyle.Regular), DropDownStyle=ComboBoxStyle.DropDownList };
        private readonly Panel voicePage = new Panel { Dock=DockStyle.Fill }, editPage = new Panel { Dock=DockStyle.Fill };
        private readonly ContextMenuStrip backgrounds = new ContextMenuStrip();
        private readonly PreviewButton upscale = new PreviewButton("quality", "AI 超分", false);
        private System.Threading.CancellationTokenSource generating;
        private static readonly Dictionary<string,string> qualityModes =
            new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private bool placing;
        private bool EditMode { get { return drawer.Visible && editTab.Selected; } }
        private PaintingSpot Selected { get { return spots.SelectedItem as PaintingSpot; } }
        private RectangleF pending;
        private Image backdrop;
        private Bitmap coverImage;
        private int backgroundVersion;
        private static string backgroundFolder;
        private readonly PreviewButton swap = new PreviewButton("switch","切换 EX",false);
        private readonly Timer timer = new Timer { Interval=16 };
        private readonly Stopwatch watch = Stopwatch.StartNew();
        private readonly Random random = new Random();
        private readonly VoicePlayer audio = new VoicePlayer();
        private VoiceLibrary voices;
        private StaticPaintingEngine engine, previous;
        private double switched, pauseUntil, autoAt, speechAt, clearAt;
        private float zoom = 1;
        private Point offset, down, last;
        private PaintingSpot pressed;
        private bool moving, immersive, restoreDrawer;
        private Rectangle savedBounds;
        private FormBorderStyle savedStyle;
        private FormWindowState savedWindow;
        private readonly string original;
        private static readonly Dictionary<string,string> variants = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private int Px(int value) { return PreviewTheme.Px(this,value); }
        private double Now { get { return watch.Elapsed.TotalSeconds; } }

        private static TogglePill Pill(string title, bool on)
        {
            return new TogglePill { Text=title, Checked=on, AccessibleName=title };
        }

        private static Label Caption(string title, DockStyle dock)
        {
            return new Label { Text=title, Dock=dock, ForeColor=PreviewTheme.InkPrimary, AutoEllipsis=true,
                TextAlign=ContentAlignment.MiddleLeft, Font=UiTheme.F(9,FontStyle.Bold), UseMnemonic=false };
        }

        public PaintingPreview(ModelInfo model, Rectangle area)
        {
            AppBrand.ApplyWindowIcon(this);
            original = model.TextureFirstPath;
            string remembered;
            engine = new StaticPaintingEngine(variants.TryGetValue(original, out remembered) && File.Exists(remembered) ? remembered : original);
            Text = string.IsNullOrWhiteSpace(model.DisplayName) ? model.AssetName : model.DisplayName;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(Px(660),Px(400));
            Size = new Size(Math.Min(Px(1360),area.Width),Math.Min(Px(820),area.Height));
            Location = new Point(area.Left+(area.Width-Width)/2, area.Top+(area.Height-Height)/2);
            BackColor = PreviewTheme.BarBg;
            Controls.AddRange(new Control[] { canvas, drawer, bottom, bar });
            bar.Height=Px(62);
            bar.Padding=new Padding(Px(14),Px(12),0,0);
            var badge=Caption("静态立绘",DockStyle.None);
            badge.ForeColor=PreviewTheme.Teal;
            badge.BackColor=PreviewTheme.BarSub;
            badge.TextAlign=ContentAlignment.MiddleCenter;
            var name=Caption(Text,DockStyle.None);
            var fullscreen=new PreviewButton("fullscreen","沉浸全屏",true);
            var options=new DrawerButton("语音与互动");
            var theme=new PreviewButton("background","背景",false);
            AddTop(badge,76);
            AddTop(name,160);
            foreach (var item in new[] { touch,markers,automatic,sound,breath }) AddTop(item,68);
            AddTop(swap,108);
            AddTop(fullscreen,116);
            AddTop(options,124);
            AddTop(upscale,108);
            upscale.Click+=delegate {
                var menu=BuildUpscaleMenu();
                menu.Closed+=delegate { if(IsHandleCreated) BeginInvoke((Action)menu.Dispose); else menu.Dispose(); };
                menu.Show(upscale,new Point(upscale.Width,upscale.Height),ToolStripDropDownDirection.BelowLeft);
            };
            AddTop(theme,86);
            SetupMenus(theme);
            Action arrange=delegate {
                int available=bar.ClientSize.Width-bar.Padding.Horizontal-name.Margin.Horizontal-
                    bar.Controls.Cast<Control>().Where(c=>c!=name && (c!=swap || engine.Pair!=null))
                        .Sum(c=>c.Width+c.Margin.Horizontal);
                name.Width=available>=Px(76) ? available : Px(90);
                bar.Height=Px(available>=Px(76) ? 62 : 96);
            };
            bar.Resize+=delegate { arrange(); };
            arrange();
            RestoreUpscale(qualityModes.TryGetValue(original,out remembered) ? remembered : "");
            options.Click+=delegate { drawer.Visible=!drawer.Visible; options.Selected=drawer.Visible; };
            fullscreen.Click+=delegate { Fullscreen(); };
            swap.Click+=delegate { SwitchVariant(); };
            sound.CheckedChanged+=delegate { if(!sound.Checked) audio.Dispose(); };
            automatic.CheckedChanged+=delegate { Schedule(); };
            drawer.Width=Px(294);
            drawer.Padding=new Padding(Px(14));
            var heading=Caption("表情快选",DockStyle.Top);
            heading.Height=Px(32);
            var listTitle=Caption("语音与台词",DockStyle.Top);
            listTitle.Height=Px(40);
            faces.Height=Px(80);
            library.Font=UiTheme.F(9,FontStyle.Regular);
            library.ItemHeight=Px(52);
            library.DrawItem+=DrawLine;
            library.MouseClick+=delegate(object sender, MouseEventArgs e) {
                int index=library.IndexFromPoint(e.Location);
                if(index>=0) Speak((string)library.Items[index],true);
            };
            voicePage.Controls.AddRange(new Control[] { library,listTitle,faces,heading });
            SetupEditor();
            bottom.Height=Px(54);
            bottom.Padding=new Padding(Px(16),Px(10),Px(16),Px(10));
            status.Width=Px(154);
            status.ForeColor=PreviewTheme.Accent;
            zoomLabel.Width=Px(76);
            zoomLabel.TextAlign=ContentAlignment.MiddleCenter;
            var fit=new PreviewButton("fit","适应",false) { Dock=DockStyle.Right, Width=Px(86) };
            fit.Click+=delegate { Fit(); };
            bottom.Controls.AddRange(new Control[] { subtitle,status,zoomLabel,fit });
            canvas.Paint+=PaintStage;
            canvas.MouseDown+=Press;
            canvas.MouseMove+=MovePointer;
            canvas.MouseUp+=Release;
            canvas.MouseWheel+=Wheel;
            canvas.MouseDoubleClick+=delegate { if(!EditMode) Fit(); };
            canvas.MouseEnter+=delegate { canvas.Focus(); };
            canvas.MouseCaptureChanged+=delegate { if(!canvas.Capture) { moving=false; pressed=null; pending=RectangleF.Empty; } };
            RefreshFaces();
            RefreshLibrary();
            Shown+=delegate { LoadVoices(); LoadBackground(true); };
            timer.Tick+=delegate { TickFrame(); };
            Schedule();
            timer.Start();
        }

        private void UpdateUpscale()
        {
            string mode=engine.UpscaleMode;
            upscale.AccentTint=mode!="";
            upscale.Text=(mode=="realcugan_pro_2x" || mode=="realcugan_2x") ? "AI 2×" : mode=="realcugan_4x" ? "AI 4×" :
                mode=="realesrgan_anime" ? "AI 6B" : "AI 超分";
            upscale.Invalidate();
            canvas.Invalidate();
        }

        private void RestoreUpscale(string mode)
        {
            if(mode!="" && (mode!="realesrgan_anime" || AppConfig.Load().ExperimentalRealEsrgan)
                && engine.HasUpscaleCache(mode))
            {
                try { engine.ApplyUpscale(mode); }
                catch(Exception ex) { subtitle.Text="无法读取 AI 超分缓存："+ex.Message; }
            }
            UpdateUpscale();
        }

        private void AddUpscaleItem(ContextMenuStrip menu, string mode, string title)
        {
            bool cached=mode!="" && engine.HasUpscaleCache(mode);
            if(cached) title=title+" · 已缓存";
            var item=new ToolStripMenuItem(title) { Checked=engine.UpscaleMode==mode };
            item.Click+=delegate { ChooseUpscale(mode); };
            menu.Items.Add(item);
        }

        private ContextMenuStrip BuildUpscaleMenu()
        {
            var menu=new ContextMenuStrip { Font=UiTheme.F(9,FontStyle.Regular) };
            AddUpscaleItem(menu,"","原图");
            menu.Items.Add(new ToolStripSeparator());
            var cfg=AppConfig.Load();
            string path=ExperimentalAi.ResolveRealCugan(cfg);
            if(!ExperimentalAi.HasProModel(path) && ExperimentalAi.ValidateRealCugan(path)==null)
                AddUpscaleItem(menu,"realcugan_2x","Real-CUGAN 2×（AI 超分 · 推荐）");
            else
                AddUpscaleItem(menu,"realcugan_pro_2x","Real-CUGAN Pro 2×（AI 超分 · 推荐）");
            AddUpscaleItem(menu,"realcugan_4x","Real-CUGAN 4×（AI 超分）");
            if(cfg.ExperimentalRealEsrgan)
            {
                menu.Items.Add(new ToolStripSeparator());
                AddUpscaleItem(menu,"realesrgan_anime","Real-ESRGAN Anime 6B（AI 超分 · 实验）");
            }
            menu.Items.Add(new ToolStripSeparator());
            var clear=menu.Items.Add("清除当前立绘 AI 超分缓存",null,delegate {
                try { engine.ClearUpscaleCache(); qualityModes.Remove(original); }
                catch(Exception ex) { MessageBox.Show(this,ex.Message,"清除失败"); }
                UpdateUpscale();
            });
            clear.Enabled=new[] { "realcugan_pro_2x", "realcugan_2x", "realcugan_4x", "realesrgan_anime" }.Any(engine.HasUpscaleCache);
            return menu;
        }

        private async void ChooseUpscale(string mode)
        {
            if(generating!=null) return;
            var target=engine;
            try
            {
                if(mode!="" && !target.HasUpscaleCache(mode))
                {
                    var cfg=AppConfig.Load();
                    bool anime=mode=="realesrgan_anime";
                    if(anime && !cfg.ExperimentalRealEsrgan) return;
                    string path=anime ? ExperimentalAi.ResolveRealEsrgan(cfg) : ExperimentalAi.ResolveRealCugan(cfg);
                    string issue=anime ? ExperimentalAi.ValidateRealEsrgan(path) : ExperimentalAi.ValidateRealCugan(path);
                    if(issue!=null) throw new InvalidOperationException(issue+
                        (anime ? " 请在「设置」检查路径。" : "")+
                        " 可运行 scripts\\setup-tools.ps1 或下载官方 Release 完整包。");
                    int scale=(mode=="realcugan_pro_2x" || mode=="realcugan_2x") ? 2 : 4;
                    string faces=Path.Combine(Path.GetDirectoryName(target.FileName),
                        Path.GetFileNameWithoutExtension(target.FileName)+"_faces");
                    using(var stop=new System.Threading.CancellationTokenSource())
                    using(var dialog=new Form { Text="生成 "+(anime ? "Real-ESRGAN Anime 6B" : mode=="realcugan_pro_2x" ? "Real-CUGAN Pro 2×" : "Real-CUGAN "+scale+"×")+" AI 超分",
                        FormBorderStyle=FormBorderStyle.FixedDialog, StartPosition=FormStartPosition.Manual,
                        BackColor=UiTheme.Card, MinimizeBox=false, MaximizeBox=false, Font=UiTheme.F(9,FontStyle.Regular) })
                    {
                        UiTheme.FitWindow(dialog,400,110,400,110,false);
                        dialog.Location=new Point(Left+(Width-dialog.Width)/2,Top+(Height-dialog.Height)/2);
                        var info=new Label { Dock=DockStyle.Top,Height=Px(60),TextAlign=ContentAlignment.MiddleCenter,Text="正在准备…" };
                        var cancel=UiTheme.MakeButton("取消",false,90,30);
                        cancel.Location=new Point((dialog.ClientSize.Width-cancel.Width)/2,Px(65));
                        dialog.Controls.AddRange(new Control[] { info,cancel });
                        cancel.Click+=delegate { dialog.Close(); };
                        dialog.FormClosing+=delegate { stop.Cancel(); };
                        var progress=new Progress<string>(line=>{ if(!info.IsDisposed) info.Text=line; });
                        generating=stop;
                        upscale.Enabled=false;
                        try
                        {
                            dialog.Show(this);
                            await Task.Run(()=>ExperimentalAi.GeneratePaintingAi(anime ? "realesrgan" : "realcugan",
                                path,target.FileName,target.GetUpscalePngPath(mode),scale,faces,
                                target.GetUpscaleFacesDir(mode),10240,stop.Token,progress));
                            stop.Token.ThrowIfCancellationRequested();
                        }
                        finally
                        {
                            generating=null;
                            if(!IsDisposed) upscale.Enabled=true;
                        }
                    }
                }
                if(IsDisposed || target!=engine) return;
                target.ApplyUpscale(mode);
                qualityModes[original]=mode;
                UpdateUpscale();
            }
            catch(OperationCanceledException) { }
            catch(Exception ex) { if(!IsDisposed) MessageBox.Show(this,ex.Message,"AI 超分未完成"); }
        }

        private void SetupEditor()
        {
            var tabs=new TableLayoutPanel { Dock=DockStyle.Top, Height=Px(46), ColumnCount=2, RowCount=1 };
            foreach(var tab in new[] { voiceTab,editTab })
            {
                tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
                tab.Dock=DockStyle.Fill;
                tab.Margin=new Padding(Px(2),0,Px(2),Px(10));
                tabs.Controls.Add(tab);
            }
            drawer.Controls.AddRange(new Control[] { voicePage,editPage,tabs });
            var card=new Panel { Dock=DockStyle.Top, Height=Px(210), BackColor=Color.White };
            editPage.Controls.Add(card);
            var title=Caption("编辑触点",DockStyle.None);
            title.SetBounds(Px(12),Px(10),Px(220),Px(24));
            spots.SetBounds(Px(12),Px(42),Px(240),Px(32));
            movePoint.SetBounds(Px(12),Px(84),Px(116),Px(34));
            restore.SetBounds(Px(136),Px(84),Px(116),Px(34));
            var hint=new Label { Text="编辑模式下点击画布仅选中或移动触点，不触发互动。\n修改会自动保存到当前皮肤。",
                ForeColor=PreviewTheme.InkSecondary, Font=UiTheme.F(8.5f,FontStyle.Regular) };
            hint.SetBounds(Px(12),Px(132),Px(240),Px(72));
            card.Controls.AddRange(new Control[] { title,spots,movePoint,restore,hint });
            editTab.Click+=delegate { SelectPage(true); };
            voiceTab.Click+=delegate { SelectPage(false); };
            drawer.VisibleChanged+=delegate { SelectPage(editTab.Selected); };
            spots.SelectedIndexChanged+=delegate { if(placing) SetMoving(false); };
            movePoint.Click+=delegate { SetMoving(!placing); };
            restore.Click+=delegate {
                SetMoving(false);
                try { engine.RestorePositions(); }
                catch(Exception error) { subtitle.Text=error.Message; }
            };
            SelectPage(false);
        }

        private void SelectPage(bool editing)
        {
            editTab.Selected=editPage.Visible=editing;
            voiceTab.Selected=voicePage.Visible=!editing;
            if(editing) markers.Checked=true;
            SetMoving(false);
        }

        private void SetMoving(bool enabled)
        {
            if(canvas.Capture) canvas.Capture=false;
            placing=enabled && EditMode && Selected!=null;
            canvas.Cursor=placing ? Cursors.SizeAll : Cursors.Hand;
            movePoint.Text=placing ? "完成移动" : "移动触点";
            canvas.Invalidate();
        }

        private void SetupMenus(Control theme)
        {
            backgrounds.Items.Add("加载原版背景",null,delegate { LoadBackground(false); });
            backgrounds.Items.Add("按编号匹配本地背景目录…",null,delegate {
                using(var dialog=new FolderBrowserDialog { SelectedPath=backgroundFolder ?? "" })
                {
                    if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                    backgroundFolder=dialog.SelectedPath;
                    LoadBackground(false);
                }
            });
            backgrounds.Items.Add("选择本地图片背景…",null,delegate {
                using(var dialog=new OpenFileDialog { Filter="图片|*.png;*.jpg;*.jpeg;*.bmp" })
                    if(dialog.ShowDialog(this)==DialogResult.OK) LoadBackground(false,dialog.FileName);
            });
            backgrounds.Items.Add("切换深浅底色并清除背景",null,delegate {
                ++backgroundVersion;
                SetBackdrop(null);
                canvas.BackColor=canvas.BackColor==PreviewTheme.StageDark ? PreviewTheme.StageLight : PreviewTheme.StageDark;
            });
            theme.Click+=delegate { backgrounds.Show(theme,0,theme.Height); };
        }

        private void SetBackdrop(Image image)
        {
            if(backdrop!=null) backdrop.Dispose();
            if(coverImage!=null) coverImage.Dispose();
            coverImage=null;
            backdrop=image;
            canvas.Invalidate();
        }

        private async void LoadBackground(bool quiet, string file=null)
        {
            int version=++backgroundVersion;
            string key=engine.Key, folder=backgroundFolder;
            try
            {
                var image=await Task.Run<Image>(delegate {
                    if(file!=null) using(var local=Image.FromFile(file)) return new Bitmap(local);
                    var config=AppConfig.Load();
                    using(var choice=quiet ? LivePreviewForm.FindBackground(key,config.GalleryData,null,folder)
                        : LivePreviewForm.ReadBackground(key,config,folder))
                    {
                        if(choice.Still==null) throw new InvalidDataException("未找到静态背景。");
                        var result=choice.Still;
                        choice.Still=null;
                        return result;
                    }
                });
                if(IsDisposed || Disposing || version!=backgroundVersion) image.Dispose();
                else SetBackdrop(image);
            }
            catch(Exception error)
            {
                if(!quiet && !IsDisposed && version==backgroundVersion) subtitle.Text=error.Message;
            }
        }

        private void AddTop(Control c, int width)
        {
            c.Size=new Size(Px(width),Px(32));
            c.Margin=new Padding(Px(3),0,Px(3),0);
            bar.Controls.Add(c);
        }

        private void RefreshFaces()
        {
            while(faces.Controls.Count>0) faces.Controls[0].Dispose();
            swap.Visible=engine.Pair!=null;
            swap.Text=Path.GetFileNameWithoutExtension(engine.FileName).EndsWith("_ex",StringComparison.OrdinalIgnoreCase) ? "切回常态" : "切换 EX";
            spots.Items.Clear();
            spots.Items.AddRange(engine.Spots.ToArray());
            if(spots.Items.Count>0) spots.SelectedIndex=0;
            foreach(string id in new[] { "" }.Concat(engine.Faces.Keys.OrderBy(k=>k)))
            {
                var item=new DrawerButton(id=="" ? "默认" : id) { Width=Px(id=="" ? 68 : 46), Height=Px(30) };
                item.Click+=delegate {
                    try { engine.Select(id=="" ? engine.Default : id, id!="",Now); }
                    catch(Exception error) { subtitle.Text=error.Message; }
                };
                faces.Controls.Add(item);
            }
        }

        private async void LoadVoices()
        {
            string path=engine.VoicePath;
            try
            {
                var loaded=await Task.Run(()=>VoiceLibrary.Load(path,null,null,false));
                if(IsDisposed || Disposing) return;
                voices=loaded;
                voices.Oath=VoiceSource.IsOathed(path);
                RefreshLibrary();
            }
            catch(Exception) { if(!IsDisposed && clearAt==0) subtitle.Text="未找到语音包 · 可预览台词与表情"; }
        }

        private readonly Dictionary<string,string> lines = new Dictionary<string,string>();
        private void RefreshLibrary()
        {
            library.Items.Clear();
            lines.Clear();
            string path=engine.VoicePath;
            string suffix=VoiceSource.Suffix(path);
            foreach(string cue in new[] { "touch_head","touch_2","touch_1" }.Concat(VoiceSource.PaintingCues(path)))
            {
                string file=(voices==null ? null : voices.Match(cue,null)) ?? cue+suffix;
                string line=VoiceSource.Subtitle(path,file);
                if(string.IsNullOrWhiteSpace(line) && suffix!="" && file==cue+suffix)
                {
                    file=cue;
                    line=VoiceSource.Subtitle(path,file);
                }
                if(!string.IsNullOrWhiteSpace(line) && VoiceSource.IsVoiceEntry(file,line)) lines[file]=line;
            }
            if(voices!=null)
                foreach(string cue in voices.Files.Keys.OrderBy(k=>k))
                {
                    if(lines.ContainsKey(cue)) continue;
                    string line=VoiceSource.Subtitle(path,cue) ?? "";
                    if(VoiceSource.IsVoiceEntry(cue,line)) lines[cue]=line;
                }
            library.Items.AddRange(lines.Keys.ToArray());
        }

        private void DrawLine(object sender, DrawItemEventArgs e)
        {
            if(e.Index<0) return;
            string cue=(string)library.Items[e.Index];
            var box=e.Bounds;
            using(var brush=new SolidBrush(e.Index==library.SelectedIndex ? PreviewTheme.AccentSoft : Color.White))
                e.Graphics.FillRectangle(brush,box);
            box.Inflate(-Px(10),0);
            box.Height/=2;
            TextRenderer.DrawText(e.Graphics,"▶  "+VoiceSource.VoiceTitle(cue),library.Font,box,PreviewTheme.Accent,PreviewTheme.LabelFlags);
            box.Y+=box.Height;
            TextRenderer.DrawText(e.Graphics,lines[cue],library.Font,box,PreviewTheme.InkSecondary,PreviewTheme.LabelFlags);
            e.Graphics.DrawLine(Pens.AliceBlue,box.Left,box.Bottom-1,box.Right,box.Bottom-1);
        }

        private void Schedule() { autoAt=Now+random.Next(18,27); }
        private void Speak(string action, bool exact)
        {
            Schedule();
            audio.Dispose();
            string file=voices==null ? null : voices.Match(action,exact ? action : null);
            string cue=file ?? (exact ? action : VoiceLibrary.CueName(action)+VoiceSource.Suffix(engine.VoicePath));
            string text=VoiceSource.Subtitle(engine.VoicePath,cue);
            if(string.IsNullOrEmpty(text) && !exact) text=VoiceSource.Subtitle(engine.VoicePath,VoiceLibrary.CueName(action));
            subtitle.Text=string.IsNullOrEmpty(text) ? cue : text;
            library.SelectedItem=cue;
            double length=Math.Max(2.5,subtitle.Text.Length/5.0);
            try
            {
                if(sound.Checked && file!=null)
                {
                    audio.Open(file,voices.Files[file],0);
                    audio.Sync(0,true,true);
                    length=audio.EndTime;
                }
            }
            catch(Exception) { audio.Dispose(); }
            speechAt=Now;
            clearAt=speechAt+length+1.5;
            try { engine.Speak(cue,voices!=null && voices.Oath,speechAt,length); }
            catch(Exception error) { subtitle.Text=error.Message; }
        }

        private void TickFrame()
        {
            double now=Now;
            if(audio.Cue!=null)
            {
                try { audio.Sync(now-speechAt,true,false); if(now-speechAt>=audio.EndTime) audio.Dispose(); }
                catch(Exception) { audio.Dispose(); }
            }
            if(clearAt>0 && now>=clearAt) { subtitle.Text=""; clearAt=0; }
            if(automatic.Checked && now>=autoAt && !canvas.Capture && !EditMode)
            {
                var choices=lines.Keys.Where(k=>k.StartsWith("main_")).ToArray();
                if(choices.Length>0) Speak(choices[random.Next(choices.Length)],true);
                else Speak("touch",false);
            }
            if(previous!=null && now-switched>.25) { previous.Dispose(); previous=null; }
            engine.Alpha(now);
            status.Text=(engine.Locked ? "已锁定  " : "表情  ")+(engine.Current=="" ? "默认" : engine.Current);
            if(WindowState!=FormWindowState.Minimized)
            {
                timer.Stop();
                try { canvas.Refresh(); }
                finally { if (!IsDisposed && !Disposing) timer.Start(); }
            }
        }

        private void SwitchVariant()
        {
            if(engine.Pair==null) return;
            try
            {
                var next=new StaticPaintingEngine(engine.Pair);
                if(previous!=null) previous.Dispose();
                previous=engine;
                engine=next;
                string preferred;
                RestoreUpscale(qualityModes.TryGetValue(original,out preferred) ? preferred : previous.UpscaleMode);
                switched=Now;
                variants[original]=engine.FileName;
                RefreshFaces();
                Schedule();
            }
            catch(Exception error) { subtitle.Text=error.Message; }
        }

        private RectangleF Frame(StaticPaintingEngine item, double now)
        {
            float scale=Math.Min((float)canvas.Width/item.BaseWidth,(float)canvas.Height/item.BaseHeight)*zoom;
            float wave=breath.Checked && !EditMode && !canvas.Capture && now>=pauseUntil ? StaticPaintingEngine.Breath(now) : 0;
            float w=item.BaseWidth*scale, h=item.BaseHeight*scale;
            float delta=h*wave*.003f;
            return new RectangleF((canvas.Width-w)/2+offset.X,(canvas.Height-h)/2+offset.Y-delta+item.Shake(now),w,h+delta);
        }

        private static RectangleF Map(RectangleF frame, RectangleF box)
        {
            return new RectangleF(frame.X+box.X*frame.Width,frame.Y+box.Y*frame.Height,box.Width*frame.Width,box.Height*frame.Height);
        }

        private static void Draw(Graphics g, Bitmap image, RectangleF box, float alpha)
        {
            if(alpha<=0) return;
            if(alpha>=1) { g.DrawImage(image,box); return; }
            using(var attr=new ImageAttributes())
            {
                attr.SetColorMatrix(new ColorMatrix { Matrix33=alpha });
                g.DrawImage(image,Rectangle.Round(box),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attr);
            }
        }

        private void PaintStage(object sender, PaintEventArgs e)
        {
            double now=Now;
            var g=e.Graphics;
            if(backdrop!=null && canvas.Width>0 && canvas.Height>0)
            {
                if(coverImage==null || coverImage.Size!=canvas.ClientSize)
                {
                    if(coverImage!=null) coverImage.Dispose();
                    coverImage=new Bitmap(canvas.Width,canvas.Height,PixelFormat.Format32bppPArgb);
                    float cover=Math.Max((float)canvas.Width/backdrop.Width,(float)canvas.Height/backdrop.Height);
                    float bw=cover*backdrop.Width, bh=cover*backdrop.Height;
                    using(var bg=Graphics.FromImage(coverImage))
                    {
                        bg.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        bg.PixelOffsetMode=PixelOffsetMode.HighQuality;
                        bg.DrawImage(backdrop,(canvas.Width-bw)/2,(canvas.Height-bh)/2,bw,bh);
                    }
                }
                g.DrawImageUnscaled(coverImage,0,0);
            }
            g.InterpolationMode=InterpolationMode.Bilinear;
            var frame=Frame(engine,now);
            float fade=previous==null ? 1 : Math.Min(1,(float)((now-switched)/.24));
            if(previous!=null) Draw(g,previous.Preview((int)frame.Width),Frame(previous,now),1-fade);
            float alpha=engine.Alpha(now);
            if(engine.Face==null || engine.Patch || alpha<1) Draw(g,engine.Preview((int)frame.Width),frame,fade);
            if(engine.Face!=null)
            {
                Draw(g,engine.Face,engine.Patch ? Map(frame,engine.FaceNorm) : frame,alpha*fade);
            }
            zoomLabel.Text=(frame.Width/engine.BaseWidth).ToString("P0");
            if(!markers.Checked && !EditMode) return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            foreach(var z in engine.Spots)
            {
                bool selected=EditMode && z==Selected;
                var box=Map(frame,selected && !pending.IsEmpty ? pending : z.Box);
                int r=Px(13),x=(int)(box.X+box.Width/2),y=(int)(box.Y+box.Height/2);
                var badge=new Rectangle(x-r,y-r,2*r,2*r);
                using(var brush=new SolidBrush(Color.FromArgb(240,selected ? Color.Goldenrod : z.Id=="Drag" ? PreviewTheme.Teal : PreviewTheme.Accent)))
                    g.FillEllipse(brush,badge);
                using(var pen=new Pen(Color.White,2)) g.DrawEllipse(pen,badge);
                TextRenderer.DrawText(g,z.Id=="Drag" ? "+" : "●",status.Font,badge,Color.White,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                var label=new Rectangle(x+r+Px(5),y-Px(11),Px(76),Px(22));
                PreviewTheme.Box(g,label,Px(10),Color.FromArgb(225,Color.White),PreviewTheme.AccentBorder,1);
                TextRenderer.DrawText(g,z.Name,status.Font,label,PreviewTheme.InkPrimary,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
        }

        private void Press(object sender, MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left && e.Button!=MouseButtons.Right) return;
            Schedule();
            last=down=e.Location;
            var frame=Frame(engine,Now);
            pressed=null;
            if(e.Button==MouseButtons.Left && (touch.Checked || EditMode))
            {
                if(EditMode && placing) pressed=Selected;
                else
                {
                    if(EditMode)
                        pressed=engine.Spots.FirstOrDefault(z=>Math.Abs(frame.X+frame.Width*(z.X+z.Width/2)-e.X)<=Px(13)
                            && Math.Abs(frame.Y+frame.Height*(z.Y+z.Height/2)-e.Y)<=Px(13));
                    if(pressed==null) pressed=engine.Spots.OrderBy(z=>z.Id=="Drag"?0:1)
                        .FirstOrDefault(z=>Map(frame,z.Box).Contains(e.Location));
                    if(EditMode && pressed!=null) spots.SelectedItem=pressed;
                }
            }
            moving=false;
            canvas.Capture=true;
            if(placing && pressed!=null) PreviewPoint(e.Location);
        }

        private void PreviewPoint(Point point)
        {
            var frame=Frame(engine,Now);
            pending=pressed.At((point.X-frame.X)/frame.Width,(point.Y-frame.Y)/frame.Height);
            canvas.Invalidate();
        }

        private void MovePointer(object sender, MouseEventArgs e)
        {
            if(!canvas.Capture) return;
            moving|=Math.Abs(e.X-down.X)+Math.Abs(e.Y-down.Y)>Px(5);
            if(EditMode && pressed!=null)
            {
                if(placing || moving) PreviewPoint(e.Location);
                return;
            }
            if(!moving || (pressed!=null && pressed.Id=="Drag")) return;
            offset.Offset(e.X-last.X,e.Y-last.Y);
            last=e.Location;
        }

        private void Release(object sender, MouseEventArgs e)
        {
            if(!canvas.Capture) return;
            var target=pressed;
            bool moved=moving || Math.Abs(e.X-down.X)+Math.Abs(e.Y-down.Y)>Px(5);
            if(EditMode && target!=null && (placing || moved))
            {
                PreviewPoint(e.Location);
                var old=target.Box;
                target.X=pending.X;
                target.Y=pending.Y;
                try { engine.SavePositions(); }
                catch(Exception error) { target.X=old.X; target.Y=old.Y; subtitle.Text=error.Message; }
                SetMoving(false);
            }
            canvas.Capture=false;
            pauseUntil=Now+.4;
            if(EditMode || target==null) return;
            if(target.Id=="Drag") SwitchVariant();
            else if(!moved) Speak(engine.Voice(target.Id),false);
        }

        private void Fit() { offset=Point.Empty; zoom=1; }
        private void Wheel(object sender, MouseEventArgs e)
        {
            float next=Math.Max(.25f,Math.Min(10,zoom*(float)Math.Pow(1.2,e.Delta/120.0)));
            float ratio=next/zoom;
            offset=new Point((int)(offset.X*ratio+(e.X-canvas.Width/2)*(1-ratio)),
                (int)(offset.Y*ratio+(e.Y-canvas.Height/2)*(1-ratio)));
            zoom=next;
            pauseUntil=Now+.5;
        }

        private void Fullscreen()
        {
            immersive=!immersive;
            if(immersive)
            {
                restoreDrawer=drawer.Visible;
                savedStyle=FormBorderStyle;
                savedWindow=WindowState;
                savedBounds=WindowState==FormWindowState.Normal ? Bounds : RestoreBounds;
                WindowState=FormWindowState.Normal;
                FormBorderStyle=FormBorderStyle.None;
                Bounds=Screen.FromControl(this).Bounds;
            }
            else { FormBorderStyle=savedStyle; Bounds=savedBounds; WindowState=savedWindow; }
            bar.Visible=bottom.Visible=!immersive;
            drawer.Visible=!immersive && restoreDrawer;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if(key==Keys.F11 || (key==Keys.Escape && immersive)) { Fullscreen(); return true; }
            if(key==Keys.Escape) { Close(); return true; }
            if(key==Keys.Home) { Fit(); return true; }
            return base.ProcessCmdKey(ref msg,key);
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                if(generating!=null) generating.Cancel();
                timer.Dispose();
                ++backgroundVersion;
                if(backdrop!=null) backdrop.Dispose();
                if(coverImage!=null) coverImage.Dispose();
                backgrounds.Dispose();
                audio.Dispose();
                if(engine!=null) engine.Dispose();
                if(previous!=null) previous.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
