using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    // One decoder per source. Optional thumbnail caching never adds
    // the portrait bundles to the files requested for extraction.
    internal sealed class SkinPortraitReader : IDisposable
    {
        private readonly SkinSource source;
        private readonly object gate = new object();
        private Process process;
        private bool closed;

        internal SkinPortraitReader(SkinSource source) { this.source = source; }

        internal static bool Persistent;
        private static readonly object cacheLock=new object();
        private static int epoch;
        private static string CacheRoot { get { return Path.Combine(AppPaths.BaseDir,"CardCache"); } }
        private static bool Regular(string path)
        {
            return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
        }
        internal static int ClearCache()
        {
            lock(cacheLock)
            {
                epoch++;
                if(!Directory.Exists(CacheRoot) || !Regular(CacheRoot)) return 0;
                int n=0;
                foreach(string file in Directory.GetFiles(CacheRoot,"*.portrait"))
                {
                    if(!Regex.IsMatch(Path.GetFileName(file),@"^v[12]-[A-F0-9]{64}\.portrait$") || !Regular(file)) continue;
                    using(var input=File.OpenText(file)) if(input.ReadLine()!="AL-CARD/1") continue;
                    File.Delete(file);
                    n++;
                }
                return n;
            }
        }
        private string CachePath(string key)
        {
            return PathFor("v1-",source.Root+"\n"+source.Serial+"\n"+key);
        }

        private static string PathFor(string prefix, string id)
        {
            using(var hash=System.Security.Cryptography.SHA256.Create())
                return Path.Combine(CacheRoot,prefix+BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id))).Replace("-","")+".portrait");
        }

        private static string ReadFile(string file, bool temporary)
        {
            try
            {
                var info=new FileInfo(file);
                if(!info.Exists || !Regular(CacheRoot) || !Regular(file) || info.Length>=1200000) return null;
                string[] lines=File.ReadAllLines(file);
                if(lines.Length==0 || lines[0]!="AL-CARD/1") return null;
                if(lines.Length==2 && (!temporary || info.LastWriteTimeUtc>DateTime.UtcNow.AddDays(-7)) &&
                    lines[1].Length>5 && "=~".Contains(lines[1][0]))
                {
                    try
                    {
                        using(var stream=new MemoryStream(Convert.FromBase64String(lines[1].Substring(1))))
                        using(var image=Image.FromStream(stream,false,true))
                            if(image.Width<=320 && image.Height<=400) return lines[1];
                    }
                    catch(Exception) { }
                }
                File.Delete(file);
            }
            catch(Exception) { }
            return null;
        }

        private static void SaveFile(string file,string result)
        {
            if(string.IsNullOrEmpty(result) || result.Length<=5 || !"=~".Contains(result[0]) || result.Length>=1199900) return;
            try
            {
                Directory.CreateDirectory(CacheRoot);
                if(Regular(CacheRoot))
                    using(var writer=new StreamWriter(new FileStream(file,FileMode.CreateNew,FileAccess.Write)))
                    { writer.WriteLine("AL-CARD/1"); writer.WriteLine(result); }
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
        }

        internal string Read(string key)
        {
            if(!Persistent || key.StartsWith("bg:",StringComparison.Ordinal)) return DecodeSource(key);
            string file=CachePath(key);
            int ticket;
            lock(cacheLock)
            {
                ticket=epoch;
                string hit=ReadFile(file,true);
                if(hit!=null) return hit;
            }
            string result=DecodeSource(key);
            lock(cacheLock) if(ticket==epoch && Persistent) SaveFile(file,result);
            return result;
        }

        // The library is local. Its identity must survive a change of ADB serial
        // and stay independent of the finder's optional seven-day cache.
        private readonly object requests=new object();
        internal static int Epoch { get { lock(cacheLock) return epoch; } }
        internal static string LibraryCard(ModelInfo model, SkinPortraitReader owner, int ticket)
        {
            string key=model.AssetName.Split(' ')[0];
            string file=PathFor("v2-",model.JsonPath.ToUpperInvariant()+"\n"+key);
            string line;
            lock(cacheLock) line=ReadFile(file,false);
            if(line!=null || owner==null) return line;
            // Background fill and scrolling share a single line-based decoder.
            lock(owner.requests)
            {
                lock(cacheLock)
                {
                    if(ticket!=epoch) return null;
                    line=ReadFile(file,false);
                    if(line!=null) return line;
                }
                try { line=owner.Read(key); }
                catch(Exception)
                {
                    // Never reuse a decoder with an unanswered request for another skin.
                    owner.Dispose();
                    return null;
                }
                lock(cacheLock) if(ticket==epoch) SaveFile(file,line);
                return line;
            }
        }
        private string DecodeSource(string key)
        {
            Process worker;
            lock (gate)
            {
                if (closed) return null;
                if (process == null)
                {
                    string helper = Path.Combine(Path.GetDirectoryName(AppPaths.PaintingHelperPath), "skin_cards.py");
                    string args = "-B -X utf8 " + Extractor.QuoteArg(helper) + " " + Extractor.QuoteArg(source.Root);
                    if (source.Remote) args += " " + Extractor.QuoteArg(source.Adb) + " " + Extractor.QuoteArg(source.Serial);
                    var info = new ProcessStartInfo(AppPaths.PaintingRuntimePath, args) {
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                        RedirectStandardOutput = true, RedirectStandardError = true,
                        WorkingDirectory = Path.GetDirectoryName(AppPaths.PaintingRuntimePath)
                    };
                    if (source.Remote) AndroidBridge.PrepareAdbEnvironment(info);
                    process = Process.Start(info);
                    process.BeginErrorReadLine();
                }
                worker = process;
            }
            worker.StandardInput.WriteLine(key);
            var line = worker.StandardOutput.ReadLineAsync();
            if (!line.Wait(20000)) throw new TimeoutException();
            return line.Result;
        }

        public void Dispose()
        {
            lock (gate)
            {
                closed = true;
                if (process == null) return;
                try { if (!process.HasExited) process.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                process.Dispose();
                process = null;
            }
        }
    }

    internal sealed class SkinCardGrid : Control
    {
        private sealed class Portrait
        {
            public Bitmap Image;
            public bool Shared;
            public long LoadedTick;
            public int Used;
            public void Release() { if (Image != null) Image.Dispose(); }
        }

        private readonly Dictionary<string, Portrait> cache = new Dictionary<string, Portrait>(StringComparer.OrdinalIgnoreCase);
        private readonly VScrollBar scroll = new VScrollBar { Dock = DockStyle.Right, TabStop = false };
        private readonly Font nameFont = UiTheme.F(10.5f, FontStyle.Bold);
        private readonly Font subFont = UiTheme.F(8.5f, FontStyle.Regular);
        private readonly Font tagFont = UiTheme.F(8f, FontStyle.Bold);
        private readonly HashSet<SkinChoice> picked;
        private List<SkinChoice> items = new List<SkinChoice>();
        private SkinPortraitReader reader;
        private int columns = 1, cardWidth = 1, cardHeight = 1, gap = 1, left, maxScroll;
        private int hover = -1, current, usage;
        private SkinChoice previewTarget;
        private const string PreviewLabel = "双击预览";
        private bool fetching, unavailable;
        private readonly Timer animTimer = new Timer();
        private readonly Font subStatusFont = UiTheme.F(8F, FontStyle.Regular);
        private int PrayerScale { get { return Math.Max(2, Px(2)); } }
        private int SubHeight { get { return Math.Max(Px(18), subStatusFont.Height + Px(2)); } }
        private int BlockTop { get { return LoadingArt.PrayerTop(ClientRectangle, PrayerScale, Px(10), SubHeight); } }
        private LoadingFadeCover reveal;
        private float shimmerPhase;
        private int animTick, animMode; // 0 off, 1 scanning, 2 pending portraits
        public event Action<SkinChoice> DirectCheck;
        public event Action<SkinChoice> Toggle;
        public event Action<SkinChoice> Favorite, Open;
        public bool Dark;
        // In library multi-select mode the check marks are independent of the detail pane.
        internal HashSet<ModelInfo> Batch;
        private int generation;
        public string TopPath { get { return First < items.Count && items[First].Model != null ? items[First].Model.JsonPath : null; } }
        public void Locate(ModelInfo model, string top)
        {
            picked.Clear();
            int i = items.FindIndex(c => c.Model == model);
            if (i < 0) return;
            current = i;
            picked.Add(items[i]);
            int first = items.FindIndex(c => c.Model.ContainsPath(top));
            if (first >= 0) scroll.Value = Math.Min(maxScroll, first / columns * Step);
            // Keep partially visible cards under the pointer between clicks.
            else if (items[i] != previewTarget && (Card(i).Top < 0 || Card(i).Bottom > Height))
                scroll.Value = Math.Min(maxScroll, i / columns * Step);
            Invalidate();
        }

        public SkinCardGrid(HashSet<SkinChoice> picked)
        {
            this.picked = picked;
            SetStyle(ControlStyles.StandardDoubleClick | ControlStyles.Selectable | ControlStyles.ResizeRedraw | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            TabStop = true;
            AccessibleName = "皮肤卡片，方向键浏览，空格勾选，双击右下角或按 Enter 预览";
            BackColor = UiTheme.Bg;
            Controls.Add(scroll);
            animTimer.Tick += Animate;
            pillTimer.Tick += AnimatePills;
            VisibleChanged += delegate { if (!Visible) ResetPills(); };
            HandleDestroyed += delegate { if (!Disposing) ResetPills(); };
            scroll.ValueChanged += delegate { previewTarget = null; Hover(-1); Invalidate(); };
        }

        private void SyncAnimTimer(bool scanning, bool pendingCards)
        {
            animMode = !Visible || IsDisposed || Disposing || !IsHandleCreated ? 0 :
                scanning ? 1 : pendingCards ? 2 : 0;
            if (animMode == 0) { animTimer.Stop(); return; }
            animTimer.Interval = animMode == 1 ? LoadingArt.TickIntervalMs : 40;
            animTimer.Start();
        }

        private string PortraitKey(int i)
        {
            return items[i].Model == null ? Key(items[i]) : items[i].Model.JsonPath;
        }

        private void Animate(object sender, EventArgs e)
        {
            if (!Visible || IsDisposed || Disposing || !IsHandleCreated) { animTimer.Stop(); return; }
            if (animMode == 1 && items.Count == 0 && !Enabled)
            {
                animTick = (animTick + 1) % LoadingArt.CycleTicks;
                Invalidate(LoadingArt.GetPrayerTextCenteredBounds(ClientRectangle, BlockTop, PrayerScale));
                return;
            }
            if (animMode == 2 && items.Count > 0)
            {
                shimmerPhase = (float)((Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency) % 1.5);
                bool pending = false;
                for (int i = First; i < End; i++)
                {
                    Rectangle rect = Card(i);
                    if (!ClientRectangle.IntersectsWith(rect)) continue;
                    Portrait portrait;
                    if (cache.TryGetValue(PortraitKey(i), out portrait))
                    {
                        if (portrait.LoadedTick == 0) continue;
                        if (PortraitFadeAlpha(portrait) >= 1) portrait.LoadedTick = 0;
                    }
                    else if (unavailable) continue;
                    Invalidate(rect);
                    pending = true;
                }
                if (pending) return;
            }
            SyncAnimTimer(false, false);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (items.Count == 0)
            {
                if (!Enabled) animTick = 0;
                SyncAnimTimer(!Enabled, false);
            }
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) SyncAnimTimer(false, false);
            else Invalidate();
        }

        private int fillVersion;
        private ModelInfo[] library = new ModelInfo[0];
        public void SetLibrary(IEnumerable<ModelInfo> models)
        {
            library=models.Where(m=>m.Kind!="static" && m.Kind!="face" && !string.IsNullOrEmpty(m.AssetName) &&
                !string.IsNullOrEmpty(m.JsonPath)).ToArray();
            FillLibrary();
        }

        private async void FillLibrary()
        {
            int version=++fillVersion, ticket=SkinPortraitReader.Epoch;
            var owner=reader;
            if(owner==null || library.Length==0) return;
            var snapshot=library;
            try
            {
                await Task.Run(delegate {
                    foreach(var model in snapshot)
                    {
                        if(System.Threading.Volatile.Read(ref fillVersion)!=version || ticket!=SkinPortraitReader.Epoch) return;
                        if(SkinPortraitReader.LibraryCard(model,owner,ticket)==null) return;
                    }
                });
                if(version!=fillVersion || IsDisposed) return;
                foreach(var item in cache.Where(p=>p.Value.Image==null).ToArray()) cache.Remove(item.Key);
                Invalidate();
            }
            catch(Exception) { /* A detached device must not prevent local reads. */ }
        }

        public void SetSource(SkinSource source)
        {
            if (reader != null) reader.Dispose();
            generation++;
            reader = source == null ? null : new SkinPortraitReader(source);
            unavailable = false;
            foreach (var image in cache.Values) image.Release();
            cache.Clear();
            FillLibrary();
            Invalidate();
        }

        public void SetItems(List<SkinChoice> value)
        {
            if (reveal != null) reveal.Dispose();
            reveal = items.Count == 0 && value.Count > 0 ? LoadingFadeCover.FreezeControl(this) : null;
            ResetPills();
            items = value;
            previewTarget = null;
            current = 0;
            Hover(-1);
            scroll.Value = 0;
            Arrange();
            if (reveal != null) { Update(); reveal.Fade(160); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Stop();
                animTimer.Dispose();
                pillTimer.Dispose();
                if (reveal != null) reveal.Dispose();
                subStatusFont.Dispose();
                SetSource(null);
                nameFont.Dispose();
                subFont.Dispose();
                tagFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private int Px(int n) { return Math.Max(1, PreviewTheme.Px(this, n)); }
        private int Step { get { return cardHeight + gap; } }
        private int First { get { return scroll.Value / Step * columns; } }
        private int End { get { return Math.Min(items.Count, ((scroll.Value + Height + Step - 1) / Step) * columns); } }

        private void Arrange()
        {
            gap = Px(12);
            int space = Math.Max(1, Width - scroll.Width - Px(5));
            columns = Math.Max(1, (space + gap) / Px(166));
            cardWidth = Math.Max(1, Math.Min(Px(190), (space + gap) / columns - gap));
            left = (space - columns * (cardWidth + gap) + gap) / 2;
            cardHeight = cardWidth * 4 / 3 + Px(31);
            int rows = (items.Count + columns - 1) / columns;
            int total = Math.Max(0, rows * Step - gap);
            maxScroll = Math.Max(0, total - Height);
            scroll.Value = Math.Min(scroll.Value, maxScroll);
            scroll.Maximum = Math.Max(0, total - 1);
            scroll.LargeChange = Math.Max(1, Height);
            scroll.SmallChange = Math.Max(1, Step / 3);
            scroll.Visible = maxScroll > 0;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (scroll != null) Arrange();
        }

        private Rectangle Card(int i)
        {
            return new Rectangle(left + i % columns * (cardWidth + gap), i / columns * Step - scroll.Value,
                cardWidth, cardHeight);
        }

        private int Hit(Point p)
        {
            if (p.X < left || p.Y < 0) return -1;
            int i = (p.Y + scroll.Value) / Step * columns + (p.X - left) / (cardWidth + gap);
            return i < items.Count && Card(i).Contains(p) ? i : -1;
        }

        // One timer for the visible cards. Resting cards need no timer ticks.
        private sealed class PillState
        {
            internal float Hot, Check, FromHot, FromCheck, TargetHot, TargetCheck;
            internal long Started;
        }
        private readonly Timer pillTimer = new Timer { Interval = 16 };
        private readonly Dictionary<int, PillState> pills = new Dictionary<int, PillState>();

        private void ResetPills()
        {
            pillTimer.Stop();
            pills.Clear();
        }

        private PillState Pill(int index, bool hot, bool check)
        {
            float h = hot ? 1 : 0, c = check ? 1 : 0;
            PillState p;
            if (!pills.TryGetValue(index, out p) || !Visible || !IsHandleCreated || !Application.MessageLoop)
                pills[index] = p = new PillState { Hot = h, TargetHot = h, Check = c, TargetCheck = c };
            else if (p.TargetHot != h || p.TargetCheck != c)
            {
                p.FromHot = p.Hot; p.FromCheck = p.Check;
                p.TargetHot = h; p.TargetCheck = c;
                p.Started = Stopwatch.GetTimestamp();
                pillTimer.Start();
            }
            return p;
        }

        private void AnimatePills(object sender, EventArgs e)
        {
            if (!Visible || !IsHandleCreated) { ResetPills(); return; }
            long now = Stopwatch.GetTimestamp();
            bool moving = false;
            for (int i = First; i < End; i++)
            {
                PillState p;
                if (!pills.TryGetValue(i, out p) || p.Started == 0) continue;
                float t = PreviewTheme.EaseOut((now - p.Started) / (.14f * Stopwatch.Frequency));
                p.Hot = p.FromHot + (p.TargetHot - p.FromHot) * t;
                p.Check = p.FromCheck + (p.TargetCheck - p.FromCheck) * t;
                if (t >= 1) p.Started = 0;
                else moving = true;
                Invalidate(Card(i));
            }
            if (!moving) pillTimer.Stop();
        }

        private Rectangle Corner(Rectangle box, bool leftPill)
        {
            int pad = Px(9);
            return new Rectangle(box.Right - pad - Px(leftPill ? 46 : 21), box.Top + pad, Px(21), Px(21));
        }

        private void Hover(int i)
        {
            if (hover == i) return;
            hover = i;
            Cursor = i < 0 ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }

        internal static string Description(SkinChoice c)
        {
            if(c.Model!=null && c.Model.MissingForm!=null)
                return c.Display+"  ·  缺 "+c.Model.MissingForm+"\n双击预览当前形态。通过「筛选 → 检查资源并查找补全来源」补全。";
            if (c.Model != null) return c.Display + "   " + c.State + "\n" +
                (c.Model.Forms==null ? c.Model.JsonPath : "双形态 · 两份动态立绘，可在详情或预览中切换\n" + string.Join("\n",c.Model.Forms.Select(m=>m.AssetName))) +
                "\n单击选中 · 双击预览 · 星标收藏";
            return c.Display + "   " + c.CardType + (c.OtherForm == null ? "" : "（动态立绘）") + "   " + ModelScanner.FormatSize(c.Size) + "\n" +
                string.Join("\n", c.Files.Select(f => f.Relative));
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Hover(Hit(e.Location)); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(-1); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            SkinChoice previous = previewTarget;
            previewTarget = null;
            int i = Hit(e.Location);
            if (i < 0) return;
            SkinChoice choice = items[i];
            Rectangle box = Card(i);
            var inner = Rectangle.Inflate(box, -Px(2), -Px(2));
            bool star = Batch == null && Favorite != null && choice.Model != null && Corner(inner, false).Contains(e.Location);
            bool direct = Favorite != null && choice.Model != null && Corner(inner, true).Contains(e.Location);
            bool previewLink = choice.Model == null && Open != null && e.Y >= box.Bottom - Px(32) &&
                e.X >= box.Right - Px(11) - TextRenderer.MeasureText(PreviewLabel, subFont).Width;
            bool canPreview = Batch == null && !star && !direct && (choice.Model != null || previewLink);
            if (e.Clicks > 1)
            {
                if (e.Clicks == 2 && e.Button == MouseButtons.Left && canPreview && previous == choice && Open != null)
                    Open(choice);
                return;
            }
            Focus();
            current = i;
            if (e.Button == MouseButtons.Right && choice.Model != null && Batch == null) { if (Toggle != null) Toggle(choice); return; }
            if (e.Button != MouseButtons.Left) return;
            if (direct && DirectCheck != null) { DirectCheck(choice); Invalidate(); return; }
            if (star) { Favorite(choice); Invalidate(); return; }
            if (canPreview) previewTarget = choice;
            if (!previewLink && Toggle != null) Toggle(choice);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            scroll.Value = Math.Max(0, Math.Min(maxScroll, scroll.Value - e.Delta * Step / 240));
            Hover(Hit(e.Location));
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Enter: return Open != null;
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.Home:
                case Keys.End: case Keys.PageUp: case Keys.PageDown: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            previewTarget = null;
            if (items.Count == 0) return;
            int page = Math.Max(1, Height / Step) * columns;
            switch (e.KeyCode)
            {
                case Keys.Left: current--; break;
                case Keys.Right: current++; break;
                case Keys.Up: current -= columns; break;
                case Keys.Down: current += columns; break;
                case Keys.Home: current = 0; break;
                case Keys.End: current = items.Count - 1; break;
                case Keys.PageUp: current -= page; break;
                case Keys.PageDown: current += page; break;
                case Keys.Enter:
                    if (Batch != null) base.OnKeyDown(e);
                    else if (Open != null) Open(items[current]);
                    e.SuppressKeyPress = true;
                    return;
                case Keys.Space: if (Toggle != null) Toggle(items[current]); break;
                default: base.OnKeyDown(e); return;
            }
            e.SuppressKeyPress = true;
            current = Math.Max(0, Math.Min(items.Count - 1, current));
            Rectangle rect = Card(current);
            if (rect.Top < 0) scroll.Value += rect.Top;
            else if (rect.Bottom > Height) scroll.Value = Math.Min(maxScroll, scroll.Value + rect.Bottom - Height);
            Invalidate();
        }

        private static string Key(SkinChoice choice)
        {
            // The first member of a combined entry is its Live2D variant.
            return choice.Key.Split(' ')[0];
        }

        // Older libraries may have no saved card yet. Reuse exact local index
        // thumbnails when available, without starting Python or model inference.
        private sealed class CardRef { public string assetKey { get; set; } }
        private static readonly Lazy<Dictionary<string,string>> localCards =
            new Lazy<Dictionary<string,string>>(LoadLocalCards);
        private static Dictionary<string,string> LoadLocalCards()
        {
            var cards=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var root=Path.Combine(AppPaths.BaseDir,"CharacterSearch");
                string name=File.ReadAllText(Path.Combine(root,"current.txt")).Trim();
                if(!Regex.IsMatch(name,@"^index-[a-fA-F0-9]{32}$")) return cards;
                var refs=new FileInfo(Path.Combine(root,name,"refs.json"));
                var thumbs=new FileInfo(Path.Combine(root,name,"thumbs.json"));
                if(refs.Length>2097152 || thumbs.Length>33554432) return cards;
                var json=new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength=33554432 };
                var rows=json.Deserialize<CardRef[]>(File.ReadAllText(refs.FullName));
                var data=json.Deserialize<string[]>(File.ReadAllText(thumbs.FullName));
                if(rows.Length==data.Length)
                    for(int i=0;i<rows.Length;i++)
                        if(rows[i]!=null && !string.IsNullOrEmpty(rows[i].assetKey) && !string.IsNullOrEmpty(data[i]))
                            cards[rows[i].assetKey]=data[i];
            }
            catch(Exception) { /* Local index is optional. */ }
            return cards;
        }

        private static string LocalIndexCard(string key)
        {
            string image;
            return localCards.Value.TryGetValue(key,out image) ? "="+image : null;
        }

        private static Portrait Decode(string line)
        {
            var result = new Portrait();
            if (string.IsNullOrEmpty(line) || line == "-") return result;
            result.Shared = line[0] == '~';
            using (var data = new MemoryStream(Convert.FromBase64String(line.Substring(1))))
            using (var bitmap = new Bitmap(data)) result.Image = new Bitmap(bitmap);
            return result;
        }

        // Request only one visible card at a time. Scrolling or filtering immediately
        // reprioritizes the next request without queuing thousands of old results.
        private static Portrait LocalImage(string path)
        {
            var result = new Portrait();
            try
            {
                using (var source = Image.FromFile(path))
                {
                    double k = Math.Min(320.0 / source.Width, 400.0 / source.Height);
                    result.Image = new Bitmap(source, Math.Max(1,(int)(source.Width*k)), Math.Max(1,(int)(source.Height*k)));
                }
            }
            catch { }
            return result;
        }

        private async void Fetch(string key, SkinChoice choice)
        {
            fetching = true;
            int ticket = generation, cacheTicket = SkinPortraitReader.Epoch;
            SkinPortraitReader owner = reader;
            Portrait result = null;
            try
            {
                result = await Task.Run(delegate {
                    if (choice.Model != null && (choice.Model.Kind == "static" || choice.Model.Kind == "face"))
                        return LocalImage(choice.Model.JsonPath);
                    if (choice.Model != null)
                    {
                        string local=SkinPortraitReader.LibraryCard(choice.Model,unavailable ? null : owner,cacheTicket);
                        return Decode(string.IsNullOrEmpty(local) || local=="-" ? LocalIndexCard(Key(choice)) : local);
                    }
                    if (owner == null || unavailable) return new Portrait();
                    string line = owner.Read(Key(choice));
                    return line == null ? null : Decode(line);
                });
            }
            catch (Exception) { /* The dense list and selection must survive decoder failure. */ }
            fetching = false;
            if (ticket != generation || reader != owner || IsDisposed || Disposing)
            {
                if (result != null) result.Release();
            }
            else if (result == null)
            {
                if (choice.Model != null) cache[key] = new Portrait();
                else
                {
                    unavailable = true;
                    if (owner != null) owner.Dispose();
                }
            }
            else
            {
                if (cache.Count >= Math.Max(128, End - First + 1))
                {
                    var oldest = cache.OrderBy(kv => kv.Value.Used).First();
                    oldest.Value.Release();
                    cache.Remove(oldest.Key);
                }
                result.LoadedTick = result.Image != null && Visible && IsHandleCreated ? Stopwatch.GetTimestamp() : 0;
                result.Used = ++usage;
                cache.Add(key, result);
            }
            if (IsDisposed || Disposing) return;
            bool requested = false;
            for (int i = First; i < End; i++)
            {
                string visibleKey = PortraitKey(i);
                if ((unavailable && !cache.ContainsKey(visibleKey)) ||
                    string.Equals(key, visibleKey, StringComparison.OrdinalIgnoreCase))
                {
                    Invalidate(Card(i));
                    requested = true;
                }
            }
            // A filter/scroll can move the completed item offscreen while fetching.
            if (!requested)
                for (int i = First; i < End; i++)
                    if (!cache.ContainsKey(PortraitKey(i))) { Invalidate(Card(i)); break; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            if (items.Count == 0)
            {
                bool scanning = !Enabled;
                if (scanning) LoadingArt.DrawScan(g, ClientRectangle, animTick, PrayerScale, Dark,
                    subStatusFont, "正在查找皮肤…", Px(10), SubHeight, Px(12));
                else DrawLabel(g, "没有匹配的皮肤", Font, ClientRectangle,
                    Dark ? Color.FromArgb(200, 218, 238) : UiTheme.Muted, TextFormatFlags.HorizontalCenter);
                SyncAnimTimer(scanning, false);
                return;
            }
            if (cardWidth < Px(80)) { SyncAnimTimer(false, false); return; }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            SkinChoice nextChoice = null;
            string next = null;
            bool anyPending = false;
            for (int i = First; i < End; i++)
            {
                Portrait portrait;
                string key = PortraitKey(i);
                if (cache.TryGetValue(key, out portrait)) portrait.Used = ++usage;
                else if (next == null && (items[i].Model != null || (reader != null && !unavailable)))
                {
                    next = key;
                    nextChoice = items[i];
                }
                if (ClientRectangle.IntersectsWith(Card(i)) && (portrait == null ?
                    !unavailable : portrait.LoadedTick != 0)) anyPending = true;
                if (e.ClipRectangle.IntersectsWith(Card(i))) DrawCard(g, i, portrait);
            }
            SyncAnimTimer(false, anyPending);
            if (next != null && !fetching && Visible) Fetch(next, nextChoice);
        }

        private static void DrawLabel(Graphics g, string value, Font font, Rectangle rect, Color color,
            TextFormatFlags alignment = TextFormatFlags.Left)
        {
            TextRenderer.DrawText(g, value, font, rect, color, TextFormatFlags.NoPadding |
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | alignment);
        }

        private static GraphicsPath Rounded(Rectangle rect, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Color Tint(string type)
        {
            if (type == SkinPairs.Label) return Color.FromArgb(104, 66, 180);
            if (type == "Spine" || type == "动态立绘") return Color.FromArgb(0, 113, 114);
            if (type == "Live2D") return Color.FromArgb(26, 84, 174);
            return Color.FromArgb(56, 76, 107);
        }

        private void Badge(Graphics g, string text, Color color, int x, int y)
        {
            var box = new Rectangle(x, y, TextRenderer.MeasureText(text, tagFont).Width + Px(8), Px(21));
            using (var path = Rounded(box, Px(6)))
            using (var brush = new SolidBrush(Color.FromArgb(235, color))) g.FillPath(brush, path);
            DrawLabel(g, text, tagFont, box, Color.White, TextFormatFlags.HorizontalCenter);
        }

        private static readonly Regex SkinTitle = new Regex(@"\.皮肤\d+\s*| · ", RegexOptions.Compiled);

        private static float PortraitFadeAlpha(Portrait portrait)
        {
            if (portrait.LoadedTick == 0) return 1;
            return PreviewTheme.EaseOut((Stopwatch.GetTimestamp() - portrait.LoadedTick) * 1000f /
                Stopwatch.Frequency / 180f);
        }

        private void DrawSkeleton(Graphics g, Rectangle photo, int i, float strength)
        {
            int cx = photo.X + photo.Width / 2;
            int cy = photo.Y + (photo.Height - Px(64)) / 2 + Px(10);
            Color frost = Dark ? Color.FromArgb(42, 210, 232, 255) : Color.FromArgb(88, 255, 255, 255);
            using (var silhouette = new SolidBrush(Color.FromArgb((int)(strength * frost.A), frost)))
            {
                g.FillEllipse(silhouette, cx - Px(14), cy - Px(30), Px(28), Px(28));
                g.FillPie(silhouette, cx - Px(31), cy + Px(2), Px(62), Px(50), 180, 180);
            }
            float pos = ((shimmerPhase + (i % 5) * 0.14f) % 1.5f) - 0.25f;
            int peakAlpha = (int)((Dark ? 46 : 115) * strength);
            Color clear = Color.FromArgb(0, 255, 255, 255);
            // Extend the gradient beyond both edges so the band never wraps.
            float center = (pos + 1) / 3;
            using (var shine = new LinearGradientBrush(new Rectangle(photo.X - photo.Width,
                photo.Y, 3 * photo.Width, photo.Height), clear, clear, 18f))
            {
                shine.InterpolationColors = new ColorBlend {
                    Colors = new[] { clear, clear, Color.FromArgb(peakAlpha, 255, 255, 255), clear, clear },
                    Positions = new[] { 0f, center - .075f, center, center + .075f, 1f }
                };
                g.FillRectangle(shine, photo);
            }
        }

        private void DrawCard(Graphics g, int i, Portrait portrait)
        {
            var choice = items[i];
            var box = Rectangle.Inflate(Card(i), -Px(2), -Px(2));
            var photo = new Rectangle(box.X, box.Y, box.Width, box.Height - Px(30));
            bool selected = Batch == null ? picked.Contains(choice) : Batch.Contains(choice.Model);
            bool hot = hover == i || (current == i && Focused && ShowFocusCues);
            Color tint = Tint(choice.CardType);
            int pad = Px(9);
            using (var outline = Rounded(box, Px(10)))
            {
                var state = g.Save();
                g.SetClip(outline, CombineMode.Intersect);
                using (var bg = new LinearGradientBrush(photo, Dark ? Color.FromArgb(61,79,107) : Color.FromArgb(231, 241, 252),
                    Dark ? UiTheme.Header : Color.FromArgb(152, 184, 221), 60f)) g.FillRectangle(bg, photo);
                if (portrait != null && portrait.Image != null)
                {
                    var image = portrait.Image;
                    double scale = Math.Min((double)photo.Width / image.Width, (double)photo.Height / image.Height);
                    int w = (int)Math.Round(image.Width * scale), h = (int)Math.Round(image.Height * scale);
                    var dest = new Rectangle(photo.X + (photo.Width - w) / 2, photo.Y + (photo.Height - h) / 2, w, h);
                    float alpha = PortraitFadeAlpha(portrait);
                    if (alpha >= 1) g.DrawImage(image, dest);
                    else
                    {
                        DrawSkeleton(g, photo, i, 1 - alpha);
                        using (var attrs = new ImageAttributes())
                        {
                            attrs.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
                            g.DrawImage(image, dest, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
                        }
                    }
                }
                else if (portrait == null && !unavailable) DrawSkeleton(g, photo, i, 1);
                else
                {
                    string placeholder = unavailable ? "预览组件不可用" : "暂无预览图";
                    DrawLabel(g, placeholder, subFont, photo, Dark ? Color.White : UiTheme.Muted, TextFormatFlags.HorizontalCenter);
                }
                var shade = new Rectangle(photo.X, photo.Bottom - Px(82), photo.Width, Px(82));
                using (var gradient = new LinearGradientBrush(Rectangle.Inflate(shade, 0, 2), Color.FromArgb(0, 9, 23, 49),
                    Color.FromArgb(248, 9, 23, 49), 90f))
                {
                    gradient.WrapMode = WrapMode.TileFlipY;
                    g.FillRectangle(gradient, shade);
                }
                g.FillRectangle(Dark ? Brushes.DarkSlateGray : selected ? Brushes.AliceBlue : Brushes.White, box.X, photo.Bottom, box.Width, box.Bottom - photo.Bottom);
                g.Restore(state);

                int x = box.X + pad, y = box.Y + pad;
                string kind=choice.CardType.Replace("静态立绘 + 表情","立绘 + 表情");
                Badge(g,kind,tint,x,y);
                if (portrait != null && portrait.Shared) Badge(g, "同款图", UiTheme.Header, x, y + Px(25));
                if (choice.State != null)
                    Badge(g, choice.State, choice.State == "已解包" ? Color.Teal : choice.State == "未解包" ? UiTheme.Muted : Color.DarkOrange,
                        x, y + Px(portrait != null && portrait.Shared ? 50 : 25));
                bool library = Favorite != null && choice.Model != null;
                var check = Corner(box, library);
                var pill = Pill(i, hot, library ? Batch != null && selected : selected);
                Color rest = Color.FromArgb(224 + (int)(31 * pill.Hot), Color.White);
                Color edge = PreviewTheme.LerpColor(Color.FromArgb(141, 167, 196), PreviewTheme.Accent,
                    Math.Max(pill.Check, pill.Hot));
                PreviewTheme.Box(g, check, Px(6), PreviewTheme.LerpColor(rest, PreviewTheme.Accent, pill.Check), edge, Px(1));
                if (pill.Check > 0)
                    using (var pen = new Pen(Color.FromArgb((int)(255 * pill.Check), Color.White), Px(2)) { LineJoin = LineJoin.Round })
                        g.DrawLines(pen, new[] { new Point(check.X + Px(5), check.Y + Px(10)),
                            new Point(check.X + Px(9), check.Y + Px(14)), new Point(check.X + Px(16), check.Y + Px(6)) });
                if (library)
                {
                    var right = Corner(box, false);
                    int opacity = Batch == null ? 255 : 160;
                    PreviewTheme.Box(g, right, Px(6), Color.FromArgb(opacity, Color.White),
                        Color.FromArgb(opacity, PreviewTheme.BorderMid), Px(1));
                    var star = new PointF[10];
                    for (int k = 0; k < star.Length; k++)
                    {
                        double angle = k * Math.PI / 5;
                        float radius = Px(8) * (k % 2 == 0 ? 1f : .48f);
                        star[k] = new PointF(right.X + right.Width * .5f + radius * (float)Math.Sin(angle),
                            right.Y + right.Height * .5f - radius * (float)Math.Cos(angle));
                    }
                    if (choice.Star)
                        using (Brush gold = new SolidBrush(Color.FromArgb(opacity, Color.Gold))) g.FillPolygon(gold, star);
                    using (var line = new Pen(Color.FromArgb(opacity, choice.Star ? Color.DarkOrange : UiTheme.Header), Px(1)))
                        g.DrawPolygon(line, star);
                }

                string[] title = SkinTitle.Split(choice.Display ?? "", 2);
                string name = string.IsNullOrEmpty(title[0]) ? Key(choice) : title[0];
                string skin = title.Length > 1 ? title[1] : "";
                int width = box.Width - 2 * pad;
                DrawLabel(g, name, nameFont, new Rectangle(x, photo.Bottom - Px(skin.Length > 0 ? 46 : 28), width, Px(22)), Color.White);
                DrawLabel(g, skin, subFont, new Rectangle(x, photo.Bottom - Px(24), width, Px(19)), Color.FromArgb(232, 242, 255));
                string size = choice.Model == null && Open != null ? PreviewLabel : ModelScanner.FormatSize(choice.Size);
                int sizeWidth = TextRenderer.MeasureText(size, subFont).Width;
                DrawLabel(g, choice.Key, subFont, new Rectangle(x, photo.Bottom, width - sizeWidth, Px(30)), Dark ? Color.White : UiTheme.TextColor);
                DrawLabel(g, size, subFont, new Rectangle(x + width - sizeWidth, photo.Bottom, sizeWidth, Px(30)), Dark ? Color.LightSteelBlue : choice.Model == null ? UiTheme.Accent : UiTheme.Muted, TextFormatFlags.Right);
                using (var border = new Pen(selected ? UiTheme.Accent : PreviewTheme.LerpColor(UiTheme.Border, Color.CornflowerBlue, pill.Hot),
                    selected ? Px(3) : Px(1) + Px(1) * pill.Hot)) g.DrawPath(border, outline);
            }
        }
    }
}
