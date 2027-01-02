using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    // Read only literal fields from local game tables. Never execute Lua.
    internal sealed class SkinTags
    {
        readonly Dictionary<string,string[]> rows = new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string> specials = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string> backgrounds = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string,string> dates = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        static readonly string[][] labels = {
            "未知 驱逐 轻巡 重巡 战巡 战列 轻航 航母 潜艇 航巡 航战 雷巡 维修 重炮 鱼雷艇 金币船 自爆船 潜母 超巡 运输 导驱先锋 导驱主力 潜水风帆 先锋风帆 主力风帆".Split(' '),
            "其他 白鹰 皇家 重樱 铁血 东煌 撒丁帝国 北方联合 自由鸢尾 维希教廷 鸢尾教国 郁金王国 镜幻联盟".Split(' '),
            "未分类 圣诞 和服 华服 学园 其他 泳装 礼服 万圣节 便服 夏日祭 舞台 演习 运动 赛车 医院 兔女郎 女仆 血月 童话 居家 舞蹈 温泉 办公 冒险 西部 乐园 尼罗河 忍者 怪谈".Split(' ')
        };
        static string Label(int column, int id)
        {
            if (id < 0) return "未知";
            if (id < labels[column].Length) return labels[column][id];
            if (column == 1) return id == 97 ? "META" : "未知";
            if (column == 2 && id == 9998) return "誓约";
            if (column == 2 && id == 9997) return "改造";
            return "#" + id;
        }
        // Generated from CN game tables at build time. Only a manually selected
        // directory can override the embedded data.
        internal sealed class Catalog
        {
            // A clean source build embeds only {"Pairs":[]}.
            public Catalog()
            {
                Rows = new Dictionary<string,SkinRow>();
                Tips = new Dictionary<string,Dictionary<string,Marker>>();
                Pairs = new FormPair[0];
            }

            public Dictionary<string,SkinRow> Rows { get; set; }
            public FormPair[] Pairs { get; set; }
            public Dictionary<string,Dictionary<string,Marker>> Tips { get; set; }
        }
        internal sealed class SkinRow
        {
            public int Hull { get; set; }
            public int Nation { get; set; }
            public int Theme { get; set; }
            public string Background { get; set; }
            public string Special { get; set; }
            public string Music { get; set; }
            public string Sale { get; set; }
        }
        internal sealed class FormPair
        {
            public string First { get; set; }
            public string Second { get; set; }
            public string Title { get; set; }
            public bool? Mixed { get; set; }
        }
        internal sealed class Marker
        {
            public string Icon { get; set; }
            public float X { get; set; }
            public float Y { get; set; }
            public float? ScaleX { get; set; }
            public float? ScaleY { get; set; }
            public int[] Hide { get; set; }
            public string[] Allow { get; set; }

            public Tip Create()
            {
                var tip=new Tip { Icon=Icon, X=X, Y=Y, ScaleX=ScaleX ?? 1, ScaleY=ScaleY ?? 1 };
                if(Hide!=null) tip.Hide.UnionWith(Hide);
                if(Allow!=null) tip.Allow.UnionWith(Allow);
                return tip;
            }
        }
        private static readonly Lazy<Catalog> catalog=new Lazy<Catalog>(delegate {
            using(var stream=typeof(SkinTags).Assembly.GetManifestResourceStream("SkinCatalog.json"))
            using(var reader=new StreamReader(stream))
                return new JavaScriptSerializer().Deserialize<Catalog>(reader.ReadToEnd());
        });
        internal static IEnumerable<FormPair> BuiltInPairs { get { return catalog.Value.Pairs; } }
        private static readonly Lazy<SkinTags> defaults=new Lazy<SkinTags>(delegate {
            var tags=new SkinTags();
            foreach(var entry in catalog.Value.Rows)
            {
                string key=entry.Key;
                var row=entry.Value;
                tags.rows[key]=new[]{Label(0,row.Hull),Label(1,row.Nation),Label(2,row.Theme)};
                if(row.Background!=null) tags.backgrounds[key]=row.Background;
                if(row.Special!=null) tags.specials[key]=row.Special;
                if(row.Sale!=null) tags.dates[key]=row.Sale;
            }
            return tags;
        });
        static bool UseDefault(string dir)
        {
            return string.IsNullOrEmpty(dir) || !File.Exists(Path.Combine(dir,"ship_skin_template.lua"));
        }

        static int Number(string body, string field)
        {
            int n;
            return int.TryParse(Regex.Match(body, @"(?m)^\s*" + field + @"\s*=\s*(\d+)").Groups[1].Value, out n) ? n : -1;
        }
        static MatchCollection Blocks(string dir, string name)
        {
            var path = Path.Combine(dir, name + ".lua");
            if (new FileInfo(path).Length > 64000000) throw new InvalidDataException();
            return Regex.Matches(File.ReadAllText(path), @"(?ms)^_G\.pg\.base\." + name + @"\[(\d+)\]\s*=\s*\{(.*?)^\}");
        }
        // Use only explicit, mutual links within one ship. Renderer metadata can
        // be shared across forms, so the actual bundles decide the card type.
        private sealed class FormRow
        {
            internal int Id, Next, Ship;
            internal string Painting;
        }
        internal static List<KeyValuePair<string,string>> FormLinks(string dir)
        {
            if(UseDefault(dir))
                return BuiltInPairs.Select(p=>new KeyValuePair<string,string>(p.First,p.Second)).ToList();
            var links=new List<KeyValuePair<string,string>>();
            try
            {
                var rows=new Dictionary<int,FormRow>();
                foreach(Match row in Blocks(dir,"ship_skin_template"))
                {
                    string body=row.Groups[2].Value;
                    if(body.IndexOf("next",StringComparison.Ordinal)<0) continue;
                    string change=TipField(body,"change_skin");
                    int id, next=Number(change,"next"), ship=Number(body,"ship_group");
                    if(next<=0 || ship<=0 || change.IndexOf("asmr",StringComparison.OrdinalIgnoreCase)>=0 ||
                        !int.TryParse(row.Groups[1].Value,out id) || id==next) continue;
                    string key=Regex.Match(body,"(?m)^\\s*painting\\s*=\\s*\"([A-Za-z0-9_-]{1,100})\"").Groups[1].Value;
                    if(key.Length==0 || AppUtil.IsAsmr(key) ||
                        key.StartsWith("cg_",StringComparison.OrdinalIgnoreCase) || SkinChoice.BaseKey(key)!=key) continue;
                    if(rows.ContainsKey(id)) return links;
                    rows.Add(id,new FormRow{Id=id,Next=next,Ship=ship,Painting=key});
                }
                var byName=rows.Values.ToLookup(r=>r.Painting,StringComparer.OrdinalIgnoreCase);
                foreach(var row in rows.Values)
                {
                    FormRow other;
                    if(row.Id>=row.Next || !rows.TryGetValue(row.Next,out other) ||
                        other.Next!=row.Id || other.Ship!=row.Ship ||
                        byName[row.Painting].Count()!=1 || byName[other.Painting].Count()!=1) continue;
                    links.Add(new KeyValuePair<string,string>(row.Painting,other.Painting));
                }
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
            catch(InvalidDataException) { }
            catch(ArgumentException) { }
            catch(NotSupportedException) { }
            return links;
        }

        internal sealed class SceneData
        {
            internal string Partner, Music;
        }

        // Only identifiers can become local file names. Never interpret Lua expressions.
        internal static SceneData Scene(string dir,string key)
        {
            var info=new SceneData();
            if(UseDefault(dir))
            {
                SkinRow row;
                string id=Key(key).ToLowerInvariant();
                if(catalog.Value.Rows.TryGetValue(id,out row)) info.Music=row.Music;
                foreach(var pair in BuiltInPairs)
                {
                    if(pair.First==id) info.Partner=pair.Second;
                    if(pair.Second==id) info.Partner=pair.First;
                }
                return info;
            }
            try
            {
                var rows=Blocks(dir,"ship_skin_template");
                string baseKey=Regex.Replace(key,@"(_hx|_n|_shophx)+$","");
                string target="painting = \""+baseKey+"\"";
                int next=0;
                foreach(Match row in rows)
                {
                    string body=row.Groups[2].Value;
                    if(body.IndexOf(target,StringComparison.OrdinalIgnoreCase)<0) continue;
                    info.Music=Regex.Match(body,"(?m)^\\s*bgm\\s*=\\s*\"\\s*([A-Za-z0-9_-]{1,100})\\s*\"").Groups[1].Value;
                    string change=TipField(body,"change_skin");
                    if(!AppUtil.IsAsmr(key) && !change.Contains("changeAsmr"))
                        next=Number(change,"next");
                    break;
                }
                if(next>0)
                foreach(Match row in rows)
                {
                    if(row.Groups[1].Value!=next.ToString()) continue;
                    string name=Regex.Match(row.Groups[2].Value,"(?m)^\\s*painting\\s*=\\s*\"([A-Za-z0-9_-]{1,100})\"").Groups[1].Value;
                    if(name!="" && !name.Equals(baseKey,StringComparison.OrdinalIgnoreCase) && !AppUtil.IsAsmr(name))
                        info.Partner=name;
                    break;
                }
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
            catch(InvalidDataException) { }
            return info;
        }

        internal static string PartnerPath(string file,string dir)
        {
            bool live=file.EndsWith(".model3.json",StringComparison.OrdinalIgnoreCase);
            var folder=Directory.GetParent(Path.GetFullPath(file));
            if(folder==null || folder.Parent==null || folder.Parent.Parent==null) return null;
            if(!live && folder.Parent.Parent.Name=="SpineOutput" &&
                folder.Name.Equals(SkinScanner.SpineName(file),StringComparison.OrdinalIgnoreCase)) folder=folder.Parent;
            if(folder.Parent.Parent==null) return null;
            string container=folder.Parent.Name;
            if(container!="SpineOutput" && container!="Live2DOutput") return null;
            string key=live ? Path.GetFileName(file).Replace(".model3.json","") : SkinScanner.SpineName(file);
            if(!live)
            {
                var layers=SkinScanner.SpineLayers(file);
                if(layers.Length>1)
                {
                    key=SkinScanner.SpineName(SkinScanner.SpinePrimary(layers));
                    key=key.Substring(0,key.Length-1);
                }
            }
            string variant=SkinPairs.Load(dir).Partner(key);
            if(string.IsNullOrEmpty(variant)) return null;
            string root=folder.Parent.Parent.FullName;
            foreach(bool useLive in new[]{live,!live})
            {
                string path=Path.Combine(root,useLive ? "Live2DOutput" : "SpineOutput",variant,variant);
                if(!useLive)
                    foreach(string part in new[]{"M","B","T",""})
                    foreach(string ext in new[]{".skel",".skel.dat",".json"})
                    {
                        string nested=Path.Combine(path+part,variant+part+ext);
                        if(!File.Exists(nested)) continue;
                        var layers=SkinScanner.SpineLayers(nested);
                        if(layers.Length>1 || part=="") return SkinScanner.SpinePrimary(layers);
                    }
                foreach(string suffix in useLive ? new[]{".model3.json"} : new[]{".skel",".skel.dat","M.skel","T.skel","B.skel","M.skel.dat","T.skel.dat","B.skel.dat",".json"})
                    if(File.Exists(path+suffix)) return path+suffix;
            }
            return null;
        }

        internal sealed class Tip
        {
            internal string Icon;
            internal float X,Y,ScaleX=1,ScaleY=1;
            internal readonly HashSet<int> Hide=new HashSet<int>();
            internal readonly HashSet<string> Allow=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal bool Visible(string label,bool playing)
            {
                if(playing) return label!=null && Allow.Contains(label);
                if(Hide.Count==0) return true;
                int idle=0;
                if(label!=null && label.Length>4 && label.StartsWith("idle",StringComparison.OrdinalIgnoreCase))
                    int.TryParse(label.Substring(4),out idle);
                return !Hide.Contains(idle);
            }
        }
        private static string TipField(string group,string name)
        {
            return Regex.Match(group,@"\b"+name+@"\s*=\s*\{([^{}]*)\}").Groups[1].Value;
        }
        // Schema 2 stores the compiled arrays on the preview-local skin snapshot.
        private sealed class TipGroup
        {
            public string[] drawable { get; set; }
            public string icon { get; set; }
            public float[] offset { get; set; }
            public float[] scale { get; set; }
            public int[] idle { get; set; }
            public string[] white_list { get; set; }
        }

        internal static Dictionary<string,Tip> CompiledTips(object data)
        {
            var tips = new Dictionary<string,Tip>(StringComparer.OrdinalIgnoreCase);
            var fields = data as Dictionary<string,object>;
            if (fields == null) return tips;
            var serializer = new JavaScriptSerializer();
            foreach (string key in new[] { "tips_icon", "tips_offset", "tips_scale", "idle_black_list", "anim_white_list" })
            {
                object rows;
                if (!fields.TryGetValue(key, out rows) || !(rows is System.Collections.IList)) continue;
                foreach (object row in (System.Collections.IList)rows)
                {
                    TipGroup group;
                    try { group = serializer.ConvertToType<TipGroup>(row); }
                    catch (InvalidOperationException) { continue; }
                    if (group == null || group.drawable == null) continue;
                    foreach (string id in group.drawable)
                    {
                        if (string.IsNullOrEmpty(id)) continue;
                        Tip tip;
                        if (!tips.TryGetValue(id, out tip)) tips[id] = tip = new Tip();
                        if (group.icon != null) tip.Icon = group.icon;
                        if (group.idle != null) tip.Hide.UnionWith(group.idle);
                        if (group.white_list != null) tip.Allow.UnionWith(group.white_list);
                        var pair = group.offset ?? group.scale;
                        if (pair == null || pair.Length < 2) continue;
                        if (group.offset != null && Math.Abs(pair[0]) <= 2048 && Math.Abs(pair[1]) <= 2048)
                        { tip.X = pair[0]; tip.Y = pair[1]; }
                        if (group.scale != null && pair[0] > 0 && pair[1] > 0)
                        {
                            tip.ScaleX = Math.Max(.5f, Math.Min(3, pair[0]));
                            tip.ScaleY = Math.Max(.5f, Math.Min(3, pair[1]));
                        }
                    }
                }
            }
            return tips;
        }

        internal static Dictionary<string,Tip> ReadTips(string dir,int skin)
        {
            var tips=new Dictionary<string,Tip>(StringComparer.OrdinalIgnoreCase);
            if(string.IsNullOrEmpty(dir) || !File.Exists(Path.Combine(dir,"ship_l2d_tips.lua")))
            {
                Dictionary<string,Marker> rules;
                if(catalog.Value.Tips.TryGetValue(skin.ToString(),out rules))
                    foreach(var rule in rules) tips[rule.Key]=rule.Value.Create();
                return tips;
            }
            try
            {
                string file=Path.Combine(dir,"ship_l2d_tips.lua");
                if(new FileInfo(file).Length>4000000) return tips;
                var table=File.ReadAllText(file);
                string row=Regex.Match(table,@"(?ms)^[ \t]*pg\.base\.ship_l2d_tips\["+skin+@"\]\s*=\s*\{(.*?)^\t\}").Groups[1].Value;
                foreach(Match section in Regex.Matches(row,@"(?ms)^\t\t(tips_icon|tips_offset|tips_scale|idle_black_list|anim_white_list)\s*=\s*\{(.*?)^\t\t\}"))
                foreach(Match item in Regex.Matches(section.Groups[2].Value,@"(?ms)^\t\t\t\{(.*?)^\t\t\t\}"))
                {
                    string group=item.Groups[1].Value;
                    string kind=section.Groups[1].Value;
                    foreach(Match name in Regex.Matches(TipField(group,"drawable"),"\"([A-Za-z0-9_]+)\""))
                    {
                        string id=name.Groups[1].Value;
                        Tip tip;
                        if(!tips.TryGetValue(id,out tip)) tips[id]=tip=new Tip();
                        if(kind=="tips_icon") tip.Icon=Regex.Match(group,"icon\\s*=\\s*\"(l2dui(?:_[2-6])?)\"").Groups[1].Value;
                        else if(kind=="idle_black_list")
                        {
                            foreach(Match number in Regex.Matches(TipField(group,"idle"),@"\d{1,5}")) tip.Hide.Add(int.Parse(number.Value));
                        }
                        else if(kind=="anim_white_list")
                        {
                            foreach(Match action in Regex.Matches(TipField(group,"white_list"),"\"([\\w.-]+)\"")) tip.Allow.Add(action.Groups[1].Value);
                        }
                        else
                        {
                            var values=TipField(group,kind.Substring(5)).Split(',');
                            float x,y;
                            if(values.Length<2 || !float.TryParse(values[0],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out x)
                                || !float.TryParse(values[1],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out y)) continue;
                            if(kind=="tips_offset" && Math.Abs(x)<=2048 && Math.Abs(y)<=2048) { tip.X=x; tip.Y=y; }
                            if(kind=="tips_scale" && x>0 && y>0) { tip.ScaleX=Math.Max(.5f,Math.Min(3,x)); tip.ScaleY=Math.Max(.5f,Math.Min(3,y)); }
                        }
                    }
                }
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
            return tips;
        }
        internal static HashSet<string> NativeTips(string dir,int skin)
        {
            return new HashSet<string>(ReadTips(dir,skin).Where(p=>!string.IsNullOrEmpty(p.Value.Icon)).Select(p=>p.Key),StringComparer.OrdinalIgnoreCase);
        }
        internal static SkinTags Load(string dir)
        {
            if(UseDefault(dir)) return defaults.Value;
            var tags = new SkinTags();
            try
            {
                var ships = new Dictionary<int,string[]>();
                if(File.Exists(Path.Combine(dir,"ship_data_statistics.lua"))) foreach (Match row in Blocks(dir, "ship_data_statistics"))
                {
                    int id = int.Parse(row.Groups[1].Value) / 10;
                    if (ships.ContainsKey(id)) continue;
                    var body = row.Groups[2].Value;
                    ships[id] = new[] { Label(0,Number(body,"type")), Label(1,Number(body,"nationality")) };
                }
                foreach (Match row in Blocks(dir, "ship_skin_template"))
                {
                    var body = row.Groups[2].Value;
                    var key = Regex.Match(body, "(?m)^\\s*painting\\s*=\\s*\"([\\w.-]+)\"").Groups[1].Value;
                    if(AppUtil.IsAsmr(key)) continue;
                    string[] ship;
                    if (!ships.TryGetValue(Number(body,"ship_group"), out ship)) ship = new[] {"未知","未知"};
                    var background = Regex.Match(body, "(?m)^\\s*bg\\s*=\\s*\"?([A-Za-z0-9_-]{1,32})\"?\\s*,").Groups[1].Value;
                    var special=Regex.Match(body, "(?m)^\\s*bg_sp\\s*=\\s*\"?([A-Za-z0-9_-]{1,32})\"?\\s*,").Groups[1].Value;
                    if(key.Length>0 && special.Length>0 && special!="0") tags.specials[key]=special;
                    if (key.Length>0 && background.Length>0 && background!="0") tags.backgrounds[key]=background;
                    if (key.Length > 0) tags.rows[key] = new[] {ship[0],ship[1],Label(2,Number(body,"shop_type_id"))};
                }
                var dateFile = Path.Combine(dir,"skin_dates.json");
                if (new FileInfo(dateFile).Length < 2000000)
                {
                    var data = new JavaScriptSerializer().Deserialize<Dates>(File.ReadAllText(dateFile));
                    if (data != null && data.dates != null) tags.dates = data.dates;
                }
            }
            catch (Exception) { /* Tables and release dates are optional. */ }
            return tags;
        }
        public sealed class Dates { public Dictionary<string,string> dates { get; set; } }
        internal bool Available { get { return rows.Count > 0; } }
        static string Key(string name) { return Regex.Replace(name.Split(' ')[0], @"(_hx|_n|_shophx)+$", ""); }
        internal string Background(string name)
        {
            return Backgrounds(name).FirstOrDefault();
        }
        internal IEnumerable<string> Backgrounds(string name)
        {
            string value;
            foreach(var map in new[]{specials,backgrounds})
                if(map.TryGetValue(name,out value) || map.TryGetValue(Key(name),out value)) yield return value;
        }
        internal string Date(string name) { string d; return dates.TryGetValue(Key(name),out d) ? d : ""; }
        internal string[] Get(string name)
        {
            string[] v;
            return rows.TryGetValue(name.Split(' ')[0],out v) || rows.TryGetValue(Key(name),out v) ? v : new[] {"未知","未知","未知"};
        }
        const string HiddenTheme = "#9999";
        internal IEnumerable<string> Values(int i)
        {
            return rows.Values.Select(r=>r[i]).Concat(new[]{"未知"}).Distinct()
                .Where(value=>i!=2 || value!=HiddenTheme).OrderBy(x=>x);
        }
        internal static string[] RestoreFilters(string saved)
        {
            var values=(saved ?? "").Split('|');
            if (values.Length!=3) return new[]{"","",""};
            // Older versions stored the literal menu captions, including numeric IDs.
            if (Regex.IsMatch(values[1], @"^#?[0-9]+$")) values[1]="未知";
            if (values[2]==HiddenTheme) values[2]="";
            return values;
        }
        internal bool Matches(string key, string[] filters)
        {
            var values = Get(key);
            for (int i=0;i<3;i++) if (filters[i].Length>0 && values[i]!=filters[i]) return false;
            return true;
        }
    }

    internal sealed class SkinFilterDrawer : Panel
    {
        private SkinTags tags;
        private string[] filters;
        private readonly Action apply, collapse;
        private readonly ThemedButton[] tabs = new ThemedButton[3];
        private readonly ThemedButton[] active = new ThemedButton[3];
        private readonly FlowLayoutPanel choices = new FlowLayoutPanel();
        private readonly TextBox search = new TextBox();
        private readonly SearchField field;
        private readonly string[] captions = { "舰种", "阵营", "主题" };
        private readonly Panel footer = new Panel();
        private readonly Label title = new Label { Text = "筛选皮肤", Font = UiTheme.F(11, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft };
        private readonly Label source = new Label { TextAlign = ContentAlignment.MiddleLeft };
        private readonly ThemedButton clear, chooseData, reset;
        private readonly StateTransition slide;
        private int dimension, targetHeight;
        internal bool Expanded { get; private set; }

        private int Dip(int value) { return PreviewTheme.Px(this, value); }

        internal SkinFilterDrawer(Panel host, Action changed, Action close, Action choose, Action restore)
        {
            apply = changed;
            collapse = close;
            Dock = DockStyle.Top;
            DoubleBuffered = true;
            Height = 0;
            Visible = false;
            Font = UiTheme.F(9, FontStyle.Regular);
            clear = Make("清空筛选", false, delegate {
                for (int i = 0; i < filters.Length; i++) filters[i] = "";
                search.Clear();
                apply();
            });
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                active[i] = Make("", true, delegate { filters[index] = ""; apply(); });
                tabs[i] = Make("", true, delegate {
                    dimension = index;
                    if (search.TextLength > 0) search.Clear();
                    else Rebuild();
                });
                Controls.Add(active[i]);
                Controls.Add(tabs[i]);
            }
            search.AccessibleName = "搜索舰种、阵营或主题...";
            field = new SearchField(search, true);
            search.TextChanged += delegate { Rebuild(); };
            search.HandleCreated += delegate { MainForm.SetCue(search, search.AccessibleName); };
            choices.AutoScroll = true;
            choices.WrapContents = true;
            chooseData = Make("选择游戏数据表目录…", false, choose);
            reset = Make("恢复内置数据", false, restore);
            footer.Controls.AddRange(new Control[] { source, chooseData, reset });
            Controls.AddRange(new Control[] { title, clear, field, choices, footer });
            slide = new StateTransition(this, 180);
            slide.Changed += Reveal;
            host.Controls.Add(this);
            SendToBack(); // Dock Top reserves space before all three Fill views.
            host.ClientSizeChanged += delegate { if (Expanded && !IsDisposed) Arrange(); };
        }

        internal void Theme(bool dark)
        {
            BackColor = dark ? PreviewTheme.Night : Color.White;
            ForeColor = dark ? Color.AliceBlue : PreviewTheme.InkPrimary;
            field.Dark = dark;
            footer.BackColor = dark ? PreviewTheme.NightField : PreviewTheme.BarSub;
            source.ForeColor = dark ? Color.LightSteelBlue : PreviewTheme.InkSecondary;
            Invalidate(true);
        }

        internal void Bind(SkinTags data, string[] selected, bool custom)
        {
            bool rebuild = tags != data;
            tags = data;
            filters = selected;
            source.Text = custom ? "数据源 · 本地游戏表" : "数据源 · 内置数据";
            reset.Enabled = custom;
            if (!Expanded) return;
            if (rebuild) Rebuild();
            else UpdateSelection();
        }

        internal void SetExpanded(bool open)
        {
            if (Expanded == open) return;
            Expanded = open;
            if (open)
            {
                Arrange();
                Rebuild();
                Visible = true;
            }
            slide.Set(false, open);
        }

        private void Reveal()
        {
            Height = (int)Math.Round(targetHeight * slide.Active);
            if (!Expanded && slide.Active == 0) Visible = false;
        }

        private void Arrange()
        {
            AutoScrollPosition = Point.Empty;
            int w = Parent.ClientSize.Width, pad = Dip(10), gap = Dip(6);
            int height = Parent.ClientSize.Height;
            targetHeight = Math.Max(0, Math.Min(height - Dip(64),
                Math.Max(Dip(204), Math.Min(Dip(304), height - Dip(110)))));
            // Allow the footer to be reached even when both manual input and the log are open.
            int contentHeight = Math.Max(Dip(204), targetHeight);
            AutoScrollMinSize = new Size(0, contentHeight > targetHeight ? contentHeight : 0);
            AutoScroll = contentHeight > targetHeight;
            if (contentHeight > targetHeight) w -= SystemInformation.VerticalScrollBarWidth;
            int span = w - 2 * pad;
            title.SetBounds(pad, Dip(6), TextRenderer.MeasureText(title.Text, title.Font).Width + Dip(4), Dip(28));
            int clearWidth = Math.Max(Dip(80), PreviewTheme.TextWidth(clear, clear.Text) + Dip(24));
            clear.SetBounds(w - pad - clearWidth, Dip(6), clearWidth, Dip(28));
            int cell = (span + gap) / 3;
            for (int i = 0; i < 3; i++)
                tabs[i].SetBounds(pad + i * cell, Dip(40), cell - gap, Dip(29));
            field.SetBounds(pad, Dip(76), span, Dip(30));
            footer.SetBounds(0, contentHeight - Dip(39), w, Dip(39));
            int resetWidth = PreviewTheme.TextWidth(reset, reset.Text) + Dip(24);
            int chooseWidth = PreviewTheme.TextWidth(chooseData, chooseData.Text) + Dip(24);
            reset.SetBounds(w - pad - resetWidth, Dip(6), resetWidth, Dip(27));
            chooseData.SetBounds(reset.Left - gap - chooseWidth, Dip(6), chooseWidth, Dip(27));
            source.SetBounds(pad, 0, chooseData.Left - pad, footer.Height);
            choices.SetBounds(pad, Dip(114), span, footer.Top - Dip(118));
            ArrangeChips();
            Reveal();
        }

        private void ArrangeChips()
        {
            int x = title.Right, gap = Dip(4);
            int count = filters.Count(value => value.Length > 0);
            int limit = (clear.Left - x) / Math.Max(1, count) - gap;
            foreach (var chip in active)
            {
                if (chip.Text.Length == 0) continue;
                int width = Math.Min(limit, TextRenderer.MeasureText(chip.Text, chip.Font).Width + Dip(16));
                chip.SetBounds(x, Dip(7), width, Dip(26));
                x += width + gap;
            }
        }

        private ThemedButton Make(string text, bool pill, Action click)
        {
            var button = (ThemedButton)UiTheme.MakeButton(text, false, 80, 30);
            button.Pill = pill;
            button.Click += delegate { click(); };
            return button;
        }

        private void UpdateSelection()
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                bool used = filters[i].Length > 0;
                tabs[i].Text = captions[i] + (used ? "  •" : "");
                tabs[i].Chosen = i == dimension;
                active[i].Visible = used;
                active[i].Text = used ? filters[i] + "  ×" : "";
            }
            ArrangeChips();
            foreach (Control control in choices.Controls)
            {
                var button = control as ThemedButton;
                if (button != null) button.Chosen = filters[(int)button.Tag] == button.Text;
            }
        }

        private void Rebuild()
        {
            choices.SuspendLayout();
            try
            {
                while (choices.Controls.Count > 0) choices.Controls[0].Dispose();
                choices.AutoScrollPosition = Point.Empty;
                string query = search.Text.Trim();
                for (int i = 0; i < 3; i++)
                {
                    if (query.Length == 0 && dimension != i) continue;
                    int index = i;
                    foreach (string label in tags.Values(i))
                    {
                        if (label.Length == 0 || label.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                        string value = label;
                        var button = Make(label, true, delegate {
                            filters[index] = filters[index] == value ? "" : value;
                            apply();
                        });
                        button.Tag = index;
                        button.AccessibleName = captions[index] + " " + label;
                        button.Width = Math.Max(Dip(70), TextRenderer.MeasureText(label, button.Font).Width + Dip(22));
                        button.Margin = new Padding(0, 0, Dip(8), Dip(9));
                        choices.Controls.Add(button);
                    }
                }
                if (choices.Controls.Count == 0)
                    choices.Controls.Add(new Label { Text = "没有匹配的标签", AutoSize = true });
                UpdateSelection();
            }
            finally { choices.ResumeLayout(); }
        }

        protected override bool ProcessCmdKey(ref Message m, Keys keyData)
        {
            if (keyData != Keys.Escape || !Expanded) return base.ProcessCmdKey(ref m, keyData);
            collapse();
            return true;
        }
    }

    public sealed partial class MainForm
    {
        readonly HashSet<SkinChoice> highlight = new HashSet<SkinChoice>();
        readonly LightComboBox order = new LightComboBox { DropDownStyle=ComboBoxStyle.DropDownList };
        SkinCardGrid gallery;
        SkinTags tags = new SkinTags();
        string[] filters = {"","",""};
        Button filterButton, viewButton, detailButton, resetButton, toolsButton;
        // ToggleFull still updates this legacy button. It is never added to the toolbar.
        readonly Button expandButton = new Button();
        bool resettingGallery;

        void ResetGallery()
        {
            LeaveImageRole();
            resettingGallery = true;
            try
            {
                filters = new[] { "", "", "" };
                order.SelectedIndex = 0;
                _typeFilter.SelectedIndex = 0;
                _txtSearch.Clear();
            }
            finally { resettingGallery = false; }
            ApplyFilters();
        }
        TableLayoutPanel shell, body;
        bool full;
        FormBorderStyle oldStyle;
        FormWindowState oldState;
        Rectangle oldBounds;
        float headerHeight, inputHeight, statusHeight;
        Size normalScrollSize;
        int savedSplitterDistance;
        string restorePath, restoreTop;
        readonly CancellationTokenSource galleryCancel = new CancellationTokenSource();
        static string Id(ModelInfo m) { return m.Kind + "/" + m.AssetName; }
        static IEnumerable<string> CardIds(ModelInfo item)
        {
            yield return Id(item);
            if(item.Spine!=null)
            {
                yield return Id(item.Live2D);
                yield return Id(item.Spine);
            }
            if(item.Kind!="spine") yield break;
            foreach(var form in item.Forms ?? new[]{item})
            {
                if(form.AssetName!=item.AssetName) yield return Id(form);
                if(form.LayerFiles!=null && form.LayerFiles.Length>=4)
                    foreach(string path in form.LayerFiles)
                        if(SkinScanner.SpineName(path).Equals(form.AssetName+"B2",StringComparison.OrdinalIgnoreCase))
                            yield return "spine/"+SkinScanner.SpineName(path);
            }
        }
        bool Starred(ModelInfo item) { return CardIds(item).Any(_config.Stars.Contains); }
        int RecentIndex(ModelInfo item)
        {
            return CardIds(item).Select(id=>_config.Recent.IndexOf(id)).Where(i=>i>=0).DefaultIfEmpty(-1).Min();
        }

        IEnumerable<ModelInfo> Ordered()
        {
            if (imageRole != null) return _allModels.Where(imageRole.Matches);
            IEnumerable<ModelInfo> rows = _allModels;
            if (tags.Available && filters.Any(x=>x.Length>0)) rows=rows.Where(m=>tags.Matches(m.AssetName,filters));
            switch(order.SelectedIndex)
            {
                case 1: return rows.OrderBy(m=>m.DisplayName ?? m.AssetName);
                case 2: return rows.OrderByDescending(m=>m.Modified);
                case 3: return rows.Where(m=>Starred(m));
                case 4: return rows.Where(m=>RecentIndex(m)>=0).OrderBy(RecentIndex);
                case 5: return rows.OrderByDescending(m=>tags.Date(m.AssetName),StringComparer.Ordinal);
                default: return rows;
            }
        }
        void Remember()
        {
            string id=Id(_selectedModel);
            foreach(string alias in CardIds(_selectedModel)) _config.Recent.Remove(alias);
            _config.Recent.Insert(0,id);
            if (_config.Recent.Count>100) _config.Recent.RemoveRange(100,_config.Recent.Count-100);
            if (order.SelectedIndex==4) PopulateModelList();
        }
        readonly Button allButton = UiTheme.MakeButton("全选", false, 76, 28);
        readonly Label galleryHint = new Label { Dock = DockStyle.Fill, AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.Muted,
            Font = UiTheme.F(8.5f, FontStyle.Regular), Margin = Padding.Empty };
        ModelInfo batchAnchor;

        void SetBatch(bool enabled)
        {
            gallery.Batch = enabled ? new HashSet<ModelInfo>() : null;
            gallery.AccessibleName = enabled ? "皮肤库多选，空格勾选，Ctrl+A 全选当前结果，Delete 删除所选" :
                "皮肤库，单击选中，双击预览，星标收藏";
            batchAnchor = null;
            // A new set is populated by MarkExport or ToggleAll before painting.
            if (!enabled)
            {
                if (!_updatingList && _lvModels.SelectedItems.Count == 1 && _lvModels.SelectedItems[0].Tag != _selectedModel)
                    LvModels_SelectedIndexChanged(_lvModels, EventArgs.Empty);
                UpdateBatchButtons();
                gallery.Invalidate();
                _lvModels.Invalidate();
            }
        }

        void RefreshChecks()
        {
            var batch = gallery.Batch;
            if (batch != null && batch.Count == 0) { SetBatch(false); return; }
            if (batch != null && batch.Count == 1 && !batch.Contains(_selectedModel))
                SelectCard(batch.First(), false);
            else
                UpdateBatchButtons();
            gallery.Invalidate();
            _lvModels.Invalidate();
        }

        void UpdateBatchButtons()
        {
            if (gallery == null) return;
            var batch = gallery.Batch;
            int total = _lvModels.Items.Count;
            bool ready = !_busy && !_scanning && !_deleting;
            allButton.Visible = batch != null;
            allButton.Enabled = ready && total > 0;
            allButton.Text = batch != null && batch.Count == total && total > 0 ? "取消全选" : "全选";
            int count = batch == null ? 0 : batch.Count;
            galleryHint.Visible = batch == null;
            galleryHint.Text = "单击选中  ·  双击预览  ·  ☆ 收藏  ·  F11 全屏";
            _btnDelete.Text = batch == null ? "删除已解包" : "删除所选 (" + count + ")";
            UiTheme.FitButton(_btnDelete, 112, 30);
            UiTheme.FitButton(allButton, 76, 30);
            UpdatePreviewAction(count);
            if (batchTransition != null) batchTransition.Set(false, batch != null);
            if (_btnDelete.Parent != null) _btnDelete.Parent.Invalidate();
            _btnDelete.Enabled = ready && (batch != null ? batch.Count > 0 :
                _selectedModel != null && _lvModels.SelectedItems.Count == 1);
        }

        void ToggleAll()
        {
            if (_busy || _scanning || _deleting || _lvModels.Items.Count == 0) return;
            if (gallery.Batch == null) SetBatch(true);
            var batch = gallery.Batch;
            if (batch.Count == _lvModels.Items.Count) batch.Clear();
            else foreach (ListViewItem row in _lvModels.Items) batch.Add((ModelInfo)row.Tag);
            batchAnchor = null;
            RefreshChecks();
        }

        void MarkExport(ModelInfo model, bool range)
        {
            if (_busy || _scanning || _deleting || model == null) return;
            if (gallery.Batch == null) SetBatch(true);
            var batch = gallery.Batch;
            if (range && batchAnchor != null && batchAnchor != model)
            {
                bool inside = false;
                foreach (ListViewItem row in _lvModels.Items)
                {
                    var item = (ModelInfo)row.Tag;
                    bool edge = item == batchAnchor || item == model;
                    if (inside || edge) batch.Add(item);
                    if (edge && inside) break;
                    if (edge) inside = true;
                }
            }
            else
            {
                if (!batch.Add(model)) batch.Remove(model);
                batchAnchor = model;
            }
            RefreshChecks();
        }

        void OpenGalleryPreview()
        {
            // PerformClick ignores buttons hidden with the details pane (also in fullscreen).
            if (_split.Panel2Collapsed) BtnPreview_Click(_btnPreview, EventArgs.Empty);
            else _btnPreview.PerformClick();
        }

        void GalleryKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyData == (Keys.Control | Keys.A)) ToggleAll();
            else if (e.KeyCode == Keys.Delete) _btnDelete.PerformClick();
            else if (sender == _lvModels && e.KeyCode == Keys.Space && gallery.Batch != null)
                MarkExport(_lvModels.FocusedItem == null ? _selectedModel : (ModelInfo)_lvModels.FocusedItem.Tag, e.Shift);
            else if (e.KeyCode == Keys.Enter)
                OpenGalleryPreview();
            else return;
            e.SuppressKeyPress = true;
        }

        void SelectCard(ModelInfo model, bool open)
        {
            if (model==null || _deleting) return;
            foreach (ListViewItem row in _lvModels.Items)
                if (row.Tag==model)
                {
                    _updatingList=true;
                    try
                    {
                        _lvModels.SelectedIndices.Clear();
                        row.Selected=true;
                    }
                    finally { _updatingList=false; }
                    LvModels_SelectedIndexChanged(_lvModels,EventArgs.Empty);
                    row.Focused=true;
                    row.EnsureVisible();
                    gallery.Locate(model,null);
                    if (open && _selectedModel==model) OpenGalleryPreview();
                    return;
                }
        }
        void BindGallery()
        {
            var cards=new List<SkinChoice>();
            foreach (ListViewItem row in _lvModels.Items)
            {
                var m=(ModelInfo)row.Tag;
                cards.Add(new SkinChoice { Model=m, Key=m.AssetName, Display=m.DisplayName, Type=m.DetailKind,
                    Star=Starred(m), State=m.Incomplete ? "不完整" : m.MissingForm!=null ? "缺另一形态" : "已解包" });
            }
            // A filter must never leave hidden deletion targets selected.
            if (gallery.Batch != null)
            {
                gallery.Batch.IntersectWith(cards.Select(c => c.Model));
                batchAnchor = null;
                if (_libraryRoot == null || gallery.Batch.Count == 0) SetBatch(false);
            }
            gallery.SetItems(cards);
        }
        void SaveGallery()
        {
            _config.GalleryQuery=_txtSearch.Text;
            _config.GalleryOrder=order.SelectedIndex;
            _config.GalleryKind=Array.IndexOf(GalleryKinds, _typeFilter.Text);
            _config.GalleryTags=string.Join("|",filters);
            _config.GallerySelection=imageRole != null ? beforeImagePath : ActiveModel==null ? null : ActiveModel.JsonPath;
            _config.GalleryTop=imageRole != null ? beforeImageTop : gallery.TopPath;
        }
        void SyncViewVisibility()
        {
            bool empty = _lvModels.Items.Count == 0;
            _emptyList.Visible = empty;
            _lvModels.Visible = !empty && _config.GalleryList;
            gallery.Visible = !empty && !_config.GalleryList;
        }
        void ShowView()
        {
            SyncViewVisibility();
            viewButton.Text=_config.GalleryList ? "卡片" : "列表";
            if (gallery.Visible) gallery.Locate(_selectedModel,null);
        }
        void ToggleFull()
        {
            SuspendLayout();
            shell.SuspendLayout();
            body.SuspendLayout();
            try
            {
                if (!full)
                {
                    oldStyle=FormBorderStyle; oldState=WindowState;
                    oldBounds=WindowState==FormWindowState.Normal ? Bounds : RestoreBounds;
                    savedSplitterDistance=_split.SplitterDistance;
                    normalScrollSize = AutoScrollMinSize;
                    AutoScrollPosition = Point.Empty;
                    if (!normalScrollSize.IsEmpty) AutoScrollMinSize = Size.Empty;
                    headerHeight=shell.RowStyles[0].Height;
                    statusHeight=shell.RowStyles[2].Height;
                    inputHeight=body.RowStyles[0].Height;
                    var screen=Screen.FromControl(this);
                    WindowState=FormWindowState.Normal;
                    FormBorderStyle=FormBorderStyle.None;
                    Bounds=screen.Bounds;
                }
                else
                {
                    if (!normalScrollSize.IsEmpty) AutoScrollMinSize = normalScrollSize;
                    FormBorderStyle=oldStyle;
                    Bounds=oldBounds;
                    WindowState=oldState;
                }
                full=!full;
                expandButton.Text=full ? "退出" : "全屏";
                shell.GetControlFromPosition(0,0).Visible=!full;
                shell.GetControlFromPosition(0,2).Visible=!full;
                inputRows.Parent.Visible=!full;
                shell.RowStyles[0].Height=full ? 0 : headerHeight;
                shell.RowStyles[2].Height=full ? 0 : statusHeight;
                body.RowStyles[0].Height=full ? 0 : inputHeight;
                _split.Panel2Collapsed=full || _config.GalleryCollapsed;
            }
            finally
            {
                ResumeLayout(true);
                shell.ResumeLayout(true);
                body.ResumeLayout(true);
            }
            // SplitContainer rounds the panel ratio on every resize. Restore pixels after layout.
            if (!full && !_split.Panel2Collapsed)
            {
                int max=_split.Width-_split.Panel2MinSize-_split.SplitterWidth;
                if (max>=_split.Panel1MinSize)
                    _split.SplitterDistance=Math.Max(_split.Panel1MinSize,Math.Min(max,savedSplitterDistance));
            }
            Refresh();
        }

        private async void CheckLibrary()
        {
            if(_busy || _scanning || _deleting || !await RefreshModelsAsync()) return;
            var missing=_allModels.Where(m=>m.Incomplete || m.MissingForm!=null).ToList();
            if(missing.Count==0) { _lblStatus.Text="已扫描 "+_allModels.Count+" 项，未发现关键文件缺失"; return; }
            string names=string.Join("\n",missing.Take(12).Select(m=>m.AssetName+"  "+m.KindLabel+(m.MissingForm==null ? "" : "  缺 "+m.MissingForm)));
            if(MessageBox.Show(this,"发现 "+missing.Count+" 项资源不完整，以下最多列出 12 项。\n"+names+
                "\n\n打开自动查找并筛选不完整项？确认勾选后再按当前解包设置重新提取。","检查资源",MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
            FindSkins(true);
        }

        private ContextMenuStrip GalleryMenu()
        {
            var menu = new ContextMenuStrip { Renderer = new LightMenuRenderer { Dark = _config.GalleryDark } };
            PreviewTheme.SmoothFadeMenu(menu);
            menu.Closed += delegate {
                if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)delegate { menu.Dispose(); });
                else menu.Dispose();
            };
            return menu;
        }

        private ContextMenuStrip CreateFilterMenu()
        {
            var menu = GalleryMenu();
            menu.Items.Add("清空筛选",null,delegate { filters=new[]{"","",""}; ApplyFilters(); });
            for(int n=0;n<3;n++)
            {
                int i=n;
                var group=new ToolStripMenuItem(new[]{"舰种","阵营","主题"}[i]+ "  "+filters[i]) { Enabled=tags.Available };
                foreach(string label in new[]{""}.Concat(tags.Values(i)))
                {
                    string value=label;
                    var item=new ToolStripMenuItem(value==""?"全部":value) { Checked=filters[i]==value };
                    item.Click+=delegate { filters[i]=value; ApplyFilters(); };
                    group.DropDownItems.Add(item);
                }
                menu.Items.Add(group);
            }
            if (!string.IsNullOrEmpty(_config.GalleryData))
                menu.Items.Add("恢复内置游戏数据", null, delegate { RestoreGalleryData(); });
            menu.Items.Add("选择游戏数据表目录…", null, delegate { ChooseGalleryData(); });
            return menu;
        }

        private async void RestoreGalleryData()
        {
            _config.GalleryData = null;
            _config.SaveQuiet();
            filters = new[] { "", "", "" };
            tags = SkinTags.Load(null);
            ApplyFilters();
            await RefreshModelsAsync();
        }

        private async void ChooseGalleryData()
        {
            using (var dlg = new FolderBrowserDialog {
                Description = "选择包含 ship_skin_template.lua 和 ship_data_statistics.lua 的 cfg 目录", ShowNewFolderButton = false })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string path = dlg.SelectedPath;
                if (!File.Exists(Path.Combine(path, "ship_skin_template.lua"))) { ShowError("目录中缺少 ship_skin_template.lua。"); return; }
                var data = await Task.Run(() => SkinTags.Load(path));
                if (IsDisposed) return;
                if (!data.Available) { ShowError("没有可读取的舰船及皮肤数据表。"); return; }
                tags = data;
                _config.GalleryData = path;
                _config.SaveQuiet();
                filters = new[] { "", "", "" };
                ApplyFilters();
                await RefreshModelsAsync();
            }
        }

        private SkinFilterDrawer filterDrawer;

        private void ToggleFilters()
        {
            if (filterDrawer.ContainsFocus) filterButton.Focus();
            filterDrawer.SetExpanded(!filterDrawer.Expanded);
            UpdateFilterButton();
        }

        private void UpdateFilterButton()
        {
            int count = tags.Available ? filters.Count(x => x.Length > 0) : 0;
            bool open = filterDrawer.Expanded;
            filterButton.Text = "筛选" + (count == 0 ? "" : " " + count) + (open ? " ▴" : " ▾");
            UiTheme.FitButton(filterButton, 76, 30);
            ((ThemedButton)filterButton).Chosen = open;
        }

        private ContextMenuStrip CreateToolsMenu()
        {
            var menu = GalleryMenu();
            if (_config.ExperimentalImageSearch)
            {
                string missing = ImageSearch.Missing();
                var find = menu.Items.Add("以图搜角色（实验）" + (missing == null ? "…" : " · " + missing), null,
                    delegate { OpenImageSearch(); });
                find.Enabled = missing == null;
                find.ToolTipText = missing == null ? "本地查找相似候选，可能误判" : ImageSearch.Setup;
                menu.Items.Add(new ToolStripSeparator());
            }
            menu.Items.Add(_config.GalleryDark?"浅色主题":"深色主题",null,delegate { _config.GalleryDark=!_config.GalleryDark; ThemeGallery(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("检查资源并查找补全来源",null,delegate {CheckLibrary();});
#if DATA_FETCHER
            var fetch = menu.Items.Add("补齐中文名与语音互动表…", null, delegate { OpenDataFetcher(false); });
            fetch.Enabled = DataFetcher.CanRunScript();
            fetch.ToolTipText = fetch.Enabled ? "从 GitHub 拉取国服表并生成本地名称、互动与语音数据"
                : @"缺少 scripts\fetch-data.ps1 或 tools\PaintingRuntime\python.exe，请检查安装文件";
#endif
            menu.Items.Add(_config.CachePortraits?"停用查找页缩略图缓存":"启用查找页缩略图缓存",null,delegate {
                SkinPortraitReader.Persistent=_config.CachePortraits=!_config.CachePortraits;
                _lblStatus.Text=_config.CachePortraits?"查找页缓存 7 天，已解包缩略图长期保留":"已停用查找页缓存，已解包缩略图仍保留";
            });
            menu.Items.Add("清理全部缩略图缓存",null,delegate {
                try { _lblStatus.Text="已清理 "+SkinPortraitReader.ClearCache()+" 张缩略图"; }
                catch(Exception ex){ ShowError(ex.Message); }
            });
            return menu;
        }
        void ApplyFilters()
        {
            filterDrawer.Bind(tags, filters, !string.IsNullOrEmpty(_config.GalleryData));
            UpdateFilterButton();
            _tip.SetToolTip(filterButton,tags.Available ? "舰种 / 阵营 / 主题   "+string.Join(" ",filters) : "选择游戏数据表目录以启用舰种、阵营和主题");
            PopulateModelList();
        }
        readonly Dictionary<Control,Color[]> originalColors=new Dictionary<Control,Color[]>();
        void PaintTheme(Control parent)
        {
            foreach(Control c in parent.Controls)
            {
                if (c==filterDrawer || c==_txtLog || c is ProgressBar) continue;
                if (c == footer)
                {
                    UpdateFooterColor();
                    galleryHint.ForeColor = _config.GalleryDark ? Color.AliceBlue : UiTheme.Muted;
                    continue;
                }
                var banner = c as AppBanner;
                if (banner != null)
                {
                    banner.Dark = _config.GalleryDark;
                    banner.BackColor = banner.Dark ? PreviewTheme.Night : Color.White;
                    continue;
                }
                var combo = c as LightComboBox;
                if (combo != null) { combo.Dark = _config.GalleryDark; continue; }
                var field = c as SearchField;
                if (field != null) { field.Dark = _config.GalleryDark; continue; }
                if(!originalColors.ContainsKey(c)) originalColors[c]=new[]{c.BackColor,c.ForeColor};
                var original=originalColors[c];
                var button=c as Button;
                if(_config.GalleryDark)
                {
                    bool primary=original[0]==UiTheme.Accent;
                    c.BackColor=primary ? UiTheme.Accent : c==body || c==_split || c==shell ? Color.FromArgb(12,23,40) :
                        button!=null || c is TextBox || c is ComboBox ? Color.FromArgb(43,65,91) : Color.FromArgb(24,41,63);
                    c.ForeColor=c==_btnDelete ? Color.LightSalmon : Color.AliceBlue;
                }
                else { c.BackColor=original[0]; c.ForeColor=original[1]; }
                PaintTheme(c);
            }
        }
        void ThemeGallery()
        {
            PaintTheme(this);
            filterDrawer.Theme(_config.GalleryDark);
            gallery.Dark=_config.GalleryDark;
            gallery.BackColor=gallery.Dark ? UiTheme.Header : UiTheme.Bg;
            gallery.Invalidate();
        }
        async void LoadGallerySource()
        {
            var token=galleryCancel.Token;
            string input=_txtInput.Text.Trim().Trim('"');
            string cfg=_config.GalleryData;
            var loaded=await Task.Run(()=>SkinTags.Load(cfg));
            if(token.IsCancellationRequested || IsDisposed) return;
            if(_config.GalleryData==cfg)
            {
                tags=loaded;
                restoreTop=gallery.TopPath ?? restoreTop;
                ApplyFilters();
            }
            try
            {
                var source=await Task.Run(delegate {
                    if(Directory.Exists(input) && (Directory.Exists(Path.Combine(input,"shipyardicon")) || Directory.Exists(Path.Combine(input,"painting"))))
                        return new SkinSource { Root=input };
                    return AndroidBridge.Find(token,new List<string>()).FirstOrDefault();
                });
                if(!token.IsCancellationRequested && !IsDisposed && source!=null) gallery.SetSource(source);
            }
            catch(Exception) { /* Local paintings remain available offline. */ }
        }
        Control GalleryBar(Panel host)
        {
            SkinPortraitReader.Persistent=_config.CachePortraits;
            _config.Stars=_config.Stars ?? new List<string>();
            _config.Recent=_config.Recent ?? new List<string>();
            filters=SkinTags.RestoreFilters(_config.GalleryTags);
            restorePath=_config.GallerySelection;
            restoreTop=_config.GalleryTop;
            gallery=new SkinCardGrid(highlight) { Dock=DockStyle.Fill, AccessibleName="皮肤库，单击选中，双击预览，星标收藏" };
            gallery.KeyDown += GalleryKeyDown;
            gallery.DirectCheck += choice => MarkExport(choice.Model, false);
            gallery.Toggle += delegate(SkinChoice c) {
                if (gallery.Batch != null || (ModifierKeys & Keys.Control) != 0)
                    MarkExport(c.Model, (ModifierKeys & Keys.Shift) != 0);
                else SelectCard(c.Model, false);
            };
            gallery.Open+=c=>SelectCard(c.Model,true);
            gallery.Favorite+=delegate(SkinChoice choice) {
                string id=Id(choice.Model);
                choice.Star=!Starred(choice.Model);
                foreach(string alias in CardIds(choice.Model)) _config.Stars.Remove(alias);
                if(choice.Star) _config.Stars.Add(id);
                if(order.SelectedIndex==3) PopulateModelList();
            };
            host.Controls.Add(gallery);
            _emptyList.BringToFront();
            var row=new Panel { Dock=DockStyle.Fill, Margin=Padding.Empty };
            var searchTools = new FlowLayoutPanel { Dock=DockStyle.Fill, WrapContents=false, Margin=Padding.Empty };
            var viewTools = new FlowLayoutPanel { Dock=DockStyle.Right, AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink, WrapContents=false, Margin=Padding.Empty };
            row.Controls.Add(searchTools);
            row.Controls.Add(viewTools);
            order.Items.AddRange(new object[]{"按资源名","按名称","文件最新","★ 收藏","最近打开","商店档期"});
            order.SelectedIndex=Math.Max(0,Math.Min(5,_config.GalleryOrder));
            order.SelectedIndexChanged+=delegate { PopulateModelList(); };
            order.Font = Font;
            order.Width = PreviewTheme.ComboWidth(order, 108);
            order.Margin = PreviewTheme.Insets(this, 0, 0, 6, 0);
            viewButton=UiTheme.MakeButton("列表",false,56,30);
            viewButton.Click+=delegate { _config.GalleryList=!_config.GalleryList; ShowView(); };
            filterButton=UiTheme.MakeButton("筛选 ▾",false,76,30);
            filterDrawer = new SkinFilterDrawer(host, ApplyFilters, ToggleFilters, ChooseGalleryData, RestoreGalleryData);
            filterDrawer.Theme(_config.GalleryDark);
            filterDrawer.Bind(tags, filters, !string.IsNullOrEmpty(_config.GalleryData));
            filterButton.Click += delegate { ToggleFilters(); };
            Disposed += delegate { expandButton.Dispose(); };
            detailButton=UiTheme.MakeButton("详情",false,56,30);
            detailButton.Click+=delegate {
                if(full) ToggleFull();
                _config.GalleryCollapsed=!_split.Panel2Collapsed;
                _split.Panel2Collapsed=_config.GalleryCollapsed;
                if(detailButton.Text != "详情") detailButton.Text=_config.GalleryCollapsed ? "显示详情" : "收起详情";
            };
            resetButton=UiTheme.MakeButton("重置",false,52,30);
            resetButton.Click+=delegate { ResetGallery(); };
            _tip.SetToolTip(resetButton,"清空搜索、类型和筛选，恢复默认排序");
            toolsButton=UiTheme.MakeButton("工具 ▾",false,64,30);
            toolsButton.Click+=delegate { CreateToolsMenu().Show(toolsButton,new Point(0,toolsButton.Height)); };
            _tip.SetToolTip(toolsButton,"主题、资源检查和缩略图缓存");
            order.AccessibleName="排序、收藏与最近打开";
            _tip.SetToolTip(order,order.AccessibleName);
            searchTools.Controls.AddRange(new Control[]{order,filterButton,resetButton});
            viewTools.Controls.AddRange(new Control[]{toolsButton,viewButton,detailButton});
            foreach (Button b in searchTools.Controls.OfType<Button>()) b.Margin = PreviewTheme.Insets(this, 0, 0, 5, 0);
            foreach (Button b in viewTools.Controls.OfType<Button>()) b.Margin = PreviewTheme.Insets(this, 5, 0, 0, 0);
            row.Resize += delegate {
                bool narrow = row.ClientSize.Width < PreviewTheme.Px(this, 540);
                detailButton.Text = narrow ? "详情" : _split.Panel2Collapsed ? "显示详情" : "收起详情";
                UiTheme.FitButton(detailButton, narrow ? 52 : 82, 30);
            };
            ShowView();
            return row;
        }
    }
}
