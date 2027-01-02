using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace AzurLaneL2D
{
    public static class AppPaths
    {
        public static string BaseDir
        {
            get
            {
                try
                {
                    string location = typeof(AppPaths).Assembly.Location;
                    if (!string.IsNullOrEmpty(location)) return Path.GetDirectoryName(location);
                }
                catch { }
                return AppDomain.CurrentDomain.BaseDirectory;
            }
        }
        public static string BundledCliPath { get { return Path.Combine(BaseDir, "tools", "AssetStudioModCLI", "AssetStudioModCLI.exe"); } }
        public static string DefaultOutputDir { get { return Path.Combine(BaseDir, "Output"); } }
        public static string PortableSettingsPath { get { return Path.Combine(BaseDir, "settings.json"); } }
        public static string RoamingDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AzurLaneL2DUnpacker"); } }
        public static string RoamingSettingsPath { get { return Path.Combine(RoamingDir, "settings.json"); } }
        public static string NamesJsonPath { get { return Path.Combine(BaseDir, "data", "names.json"); } }
        public static string BundledRealCuganPath { get { return Path.Combine(BaseDir, "tools", "AiUpscale", "realcugan", "realcugan-ncnn-vulkan.exe"); } }
        public static string BundledRealEsrganPath { get { return Path.Combine(BaseDir, "tools", "AiUpscale", "realesrgan", "realesrgan-ncnn-vulkan.exe"); } }
        public static string PaintingAiCacheDir
        {
            get
            {
                string path = Environment.GetEnvironmentVariable("AZURLANE_PAINTING_AI_CACHE");
                return string.IsNullOrWhiteSpace(path) ? Path.Combine(BaseDir, "CardCache", "painting_ai") : Path.GetFullPath(path);
            }
        }
        public static string PaintingRuntimePath { get { return Path.Combine(BaseDir, "tools", "PaintingRuntime", "python.exe"); } }
        public static string PaintingHelperPath { get { return Path.Combine(BaseDir, "tools", "PaintingExtractor", "painting_helper.py"); } }

        public static string PreviewRuntimeDir { get { return Path.Combine(BaseDir, "tools", "PreviewRuntime"); } }

        public static string PreviewLibrary(string name)
        {
            string file = Path.Combine(PreviewRuntimeDir, name);
            if (!File.Exists(file))
                throw new FileNotFoundException("缺少预览组件 " + name + "。请确认程序目录可写，并将对应的 64 位组件（或 Live2DCubismCore.zip）放入 tools\\PreviewRuntime 文件夹，详见 README.md 与 docs\\THIRD_PARTY_NOTICES.md。", file);
            return file;
        }

        public static string ResolveCli(string configured)
        {
            string resolved = null;
            if (!string.IsNullOrEmpty(configured))
            {
                try
                {
                    string p = configured.Trim().Trim('"');
                    resolved = Path.IsPathRooted(p) ? Path.GetFullPath(p) : Path.GetFullPath(Path.Combine(BaseDir, p));
                    if (File.Exists(resolved)) return resolved;
                }
                catch { }
            }
            if (File.Exists(BundledCliPath)) return BundledCliPath;
            return resolved != null ? resolved : BundledCliPath;
        }
        public static string ResolvePath(string configured)
        {
            if (string.IsNullOrEmpty(configured)) return "";
            try
            {
                string p = configured.Trim().Trim('"');
                return Path.IsPathRooted(p) ? Path.GetFullPath(p) : Path.GetFullPath(Path.Combine(BaseDir, p));
            }
            catch { return configured; }
        }
    }

    public static class AppUtil
    {
        // Match resource tokens and layered Spine suffixes, never the user's parent path.
        private static readonly Regex AsmrToken = new Regex(@"(?:^|_)asmr(?:[bmt]\d*)?(?:$|[_.-])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static bool IsAsmr(string name) { return name != null && AsmrToken.IsMatch(name); }
        internal static bool HiddenSkin(string name)
        {
            return IsAsmr(name) || (name != null && name.StartsWith("cg_", StringComparison.OrdinalIgnoreCase));
        }

        public static string Shorten(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (text.Length <= max) return text;
            if (max <= 1) return "\u2026";
            return text.Substring(0, max - 1) + "\u2026";
        }

        public static bool MatchesSkin(string query, string type, string searchText, bool dual = false)
        {
            if (string.IsNullOrEmpty(query)) return true;
            string[] words = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length != 1 || words[0] != query)
                return words.All(word => MatchesSkin(word, type, searchText, dual));
            if (query.Equals("l2d", StringComparison.OrdinalIgnoreCase) ||
                query.Equals("live2d", StringComparison.OrdinalIgnoreCase))
                return type == "Live2D" || type == SkinPairs.Label;
            if (query.Equals("l2d+", StringComparison.OrdinalIgnoreCase) ||
                query.Equals("live2d+", StringComparison.OrdinalIgnoreCase) || query == SkinPairs.Label)
                return dual || type == SkinPairs.Label;
            if ((type == SkinPairs.Label || type == "Spine" || type == "动态立绘") &&
                ("Spine 动态立绘").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return type.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   (searchText ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsSameOrInside(string child, string parent)
        {
            string c = Path.GetFullPath(child).TrimEnd('\\', '/');
            string p = Path.GetFullPath(parent).TrimEnd('\\', '/');
            if (string.Equals(c, p, StringComparison.OrdinalIgnoreCase)) return true;
            return c.StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static class ExtractScopes
    {
        public const string AllSkins = "allskins";
        public const string Live2D = "live2d";

        public static string Normalize(string scope)
        {
            if (string.Equals(scope, Live2D, StringComparison.OrdinalIgnoreCase)) return Live2D;
            return AllSkins;
        }

        public static bool IsAllSkins(string scope)
        {
            return !string.Equals(scope, Live2D, StringComparison.OrdinalIgnoreCase);
        }
    }

    public sealed class AppConfig
    {
        public List<string> Stars { get; set; }
        public List<string> Recent { get; set; }
        public string GalleryQuery { get; set; }
        public string GallerySelection { get; set; }
        public string GalleryTop { get; set; }
        public string GalleryTags { get; set; }
        public string GalleryData { get; set; }
        public int GalleryKind { get; set; }
        public int GalleryOrder { get; set; }
        public bool GalleryList { get; set; }
        public bool GalleryCollapsed { get; set; }
        public bool GalleryDark { get; set; }
        public bool CachePortraits { get; set; }
        public string CliPath { get; set; }
        public string OutputDir { get; set; }
        public string LastInput { get; set; }
        public string ExtractScope { get; set; }
        public bool ExtractFaces { get; set; }
        public bool OfflineLiveConfig { get; set; }
        public bool SkipDataPrompt { get; set; }
        public bool LiveDetailEnhancement { get; set; }
        public bool ExperimentalAiTextures { get; set; }
        public bool ExperimentalImageSearch { get; set; }
        public string RealCuganPath { get; set; }
        public bool ExperimentalRealEsrgan { get; set; }
        public string RealEsrganPath { get; set; }
        public string Waifu2xPath { get; set; }
        public string GroupOption { get; set; }
        public bool SearchByFilename { get; set; }
        public bool Overwrite { get; set; }
        public bool ForceBezier { get; set; }
        public bool AnimationClip { get; set; }
        public int WindowWidth { get; set; }
        public int WindowHeight { get; set; }

        public AppConfig()
        {
            CliPath = "tools\\AssetStudioModCLI\\AssetStudioModCLI.exe";
            OutputDir = "";
            LastInput = "";
            ExtractScope = ExtractScopes.AllSkins;
            ExtractFaces = false;
            GroupOption = "modelName";
            WindowWidth = 1180;
            WindowHeight = 760;
        }

        public static AppConfig Load()
        {
            string path = AppPaths.PortableSettingsPath;
            if (!File.Exists(path)) path = AppPaths.RoamingSettingsPath;
            if (!File.Exists(path)) return new AppConfig();
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;
                AppConfig c = ser.Deserialize<AppConfig>(File.ReadAllText(path, Encoding.UTF8));
                if (c == null) return new AppConfig();
                if (string.IsNullOrEmpty(c.CliPath)) c.CliPath = "tools\\AssetStudioModCLI\\AssetStudioModCLI.exe";
                c.ExtractScope = ExtractScopes.Normalize(c.ExtractScope);
                if (string.IsNullOrEmpty(c.GroupOption)) c.GroupOption = "modelName";
                if (c.WindowWidth < 900) c.WindowWidth = 1180;
                if (c.WindowHeight < 640) c.WindowHeight = 760;
                return c;
            }
            catch { return new AppConfig(); }
        }

        public bool Save(out string error)
        {
            error = null;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;
                string json = ser.Serialize(this);
                try
                {
                    File.WriteAllText(AppPaths.PortableSettingsPath, json, new UTF8Encoding(false));
                    return true;
                }
                catch (UnauthorizedAccessException)
                {
                    Directory.CreateDirectory(AppPaths.RoamingDir);
                    File.WriteAllText(AppPaths.RoamingSettingsPath, json, new UTF8Encoding(false));
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public void SaveQuiet()
        {
            string unused;
            Save(out unused);
        }
    }

    public sealed class NameMapping
    {
        private readonly Dictionary<string, string> _map;

        private NameMapping(Dictionary<string, string> map)
        {
            _map = map;
        }

        public int Count { get { return _map.Count; } }

        public static NameMapping Load(string path)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(path)) return new NameMapping(map);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;
                Dictionary<string, object> raw = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8));
                if (raw != null)
                {
                    foreach (KeyValuePair<string, object> kv in raw)
                    {
                        string val = kv.Value as string;
                        if (!string.IsNullOrEmpty(val)) map[kv.Key] = val;
                    }
                }
            }
            catch { }
            return new NameMapping(map);
        }

        internal static string CleanDisplayName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            string name = Regex.Replace(raw.Trim(), @"(?:\[\d+\])+$", "").Trim();
            return Regex.Replace(name, @"^.*?\.\s*皮肤\d+\s+(.+)$", "$1").Trim();
        }

        public string Lookup(string assetName, out bool approximate)
        {
            return CleanDisplayName(LookupRaw(assetName, out approximate));
        }

        // Keep ship names and aliases from older imports searchable.
        internal string LookupRaw(string assetName, out bool approximate)
        {
            approximate = false;
            if (string.IsNullOrEmpty(assetName)) return null;
            string key = assetName.Trim();
            string val;
            if (_map.TryGetValue(key, out val)) return val;
            string current = key;
            while (true)
            {
                int idx = current.LastIndexOf('_');
                if (idx <= 0) break;
                current = current.Substring(0, idx);
                if (_map.TryGetValue(current, out val))
                {
                    approximate = true;
                    return val;
                }
            }
            return null;
        }
    }

    internal sealed class SkinPairs
    {
        public const string Label = "双形态";

        private sealed class Link
        {
            internal string First, Second, Title;
            // A table link alone says nothing about the renderer of either file.
            internal readonly bool? Mixed;
            internal Link(string first,string second,string title,bool? mixed=null)
            {
                First=first; Second=second; Title=title; Mixed=mixed;
            }

            internal bool Connects(string a,string b)
            {
                var eq=StringComparer.OrdinalIgnoreCase;
                return (eq.Equals(a,First) && eq.Equals(b,Second)) || (eq.Equals(a,Second) && eq.Equals(b,First));
            }
        }

        private static readonly Link[] BuiltIn = SkinTags.BuiltInPairs
            .Select(p=>new Link(p.First,p.Second,p.Title,p.Mixed)).ToArray();
        private readonly Dictionary<string,Link> links=new Dictionary<string,Link>(StringComparer.OrdinalIgnoreCase);

        internal static SkinPairs Load(string dir)
        {
            var result=new SkinPairs();
            foreach(var pair in SkinTags.FormLinks(dir))
                result.Register(BuiltIn.FirstOrDefault(p=>p.Connects(pair.Key,pair.Value)) ??
                    new Link(pair.Key,pair.Value,null));
            foreach(var link in BuiltIn) result.Register(link);
            return result;
        }

        private void Register(Link link)
        {
            if(links.ContainsKey(link.First) || links.ContainsKey(link.Second)) return;
            links[link.First]=links[link.Second]=link;
        }

        internal string Partner(string key)
        {
            Link link;
            string id=SkinChoice.BaseKey(key);
            if(!links.TryGetValue(id,out link)) return null;
            string other=link.First.Equals(id,StringComparison.OrdinalIgnoreCase) ? link.Second : link.First;
            return other + key.Substring(id.Length);
        }

        internal string MissingPartner(string key,bool live)
        {
            Link link;
            string id=SkinChoice.BaseKey(key);
            // Match a known renderer on this side. A stray same-name Live2D
            // must not become one half of a two-Spine pair.
            if(!links.TryGetValue(id,out link) || !link.Mixed.HasValue ||
                (link.Mixed.Value && link.First.Equals(id,StringComparison.OrdinalIgnoreCase))!=live) return null;
            return Partner(key);
        }

        private string SpineId(string liveId)
        {
            Link link;
            string id=SkinChoice.BaseKey(liveId);
            if(links.TryGetValue(id,out link))
            {
                if(link.Mixed==false || (link.Mixed==true && !link.First.Equals(id,StringComparison.OrdinalIgnoreCase))) return null;
                return Partner(liveId);
            }
            var entry=LiveCatalog.Get(liveId);
            return entry!=null && !string.IsNullOrEmpty(entry.Alternate) &&
                !AppUtil.HiddenSkin(entry.Alternate) && !entry.Alternate.Equals(liveId,StringComparison.OrdinalIgnoreCase)
                ? entry.Alternate : null;
        }

        public static string Title(string key)
        {
            string id=SkinChoice.BaseKey(key);
            var item=BuiltIn.FirstOrDefault(p=>p.First.Equals(id,StringComparison.OrdinalIgnoreCase) ||
                p.Second.Equals(id,StringComparison.OrdinalIgnoreCase));
            return item==null ? null : item.Title;
        }

        public static string Name(string live,string spine)
        {
            return string.Equals(live,spine,StringComparison.OrdinalIgnoreCase) ? live : live+" / "+spine;
        }

        internal void MergeLive<T>(List<T> items,IEnumerable<T> live,IEnumerable<T> spine,
            Func<T,string> name,Func<T,T,T> combine)
        {
            var liveGroups=live.ToLookup(item=>SpineId(name(item)),StringComparer.OrdinalIgnoreCase);
            var spineGroups=spine.ToLookup(name,StringComparer.OrdinalIgnoreCase);
            var paired=new HashSet<T>();
            foreach(var group in liveGroups)
            {
                if(group.Key==null) continue;
                var matches=spineGroups[group.Key];
                if(group.Count()!=1 || matches.Count()!=1) continue;
                var first=group.Single();
                var second=matches.Single();
                items.Add(combine(first,second));
                paired.Add(first);
                paired.Add(second);
            }
            items.RemoveAll(paired.Contains);
        }

        internal void MergeSpine<T>(List<T> items,IEnumerable<T> spine,Func<T,string> key,
            Action<T,string> title,Func<T,T,T> combine)
        {
            var groups=spine.ToLookup(key,StringComparer.OrdinalIgnoreCase);
            foreach(var group in groups)
            {
                string id=SkinChoice.BaseKey(group.Key);
                Link link;
                if(!links.TryGetValue(id,out link)) continue;
                string caption=Title(id);
                if(caption!=null) foreach(var item in group) title(item,caption);
            }
            foreach(var group in groups)
            {
                string id=SkinChoice.BaseKey(group.Key);
                Link link;
                if(!links.TryGetValue(id,out link) || link.Mixed==true || !link.First.Equals(id,StringComparison.OrdinalIgnoreCase)) continue;
                var other=groups[Partner(group.Key)];
                if(group.Count()!=1 || other.Count()!=1) continue;
                var a=group.Single();
                var b=other.Single();
                items.Remove(a);
                items.Remove(b);
                items.Add(combine(a,b));
            }
        }
    }

    public sealed class ModelInfo
    {
        public ModelInfo Live2D { get; private set; }
        public ModelInfo Spine { get; private set; }

        internal static ModelInfo Pair(ModelInfo live, ModelInfo spine)
        {
            string name = SkinPairs.Name(live.AssetName, spine.AssetName);
            string pairTitle = SkinPairs.Title(live.AssetName);
            ModelInfo title = string.IsNullOrEmpty(live.DisplayName) ||
                (live.DisplayApproximate && !string.IsNullOrEmpty(spine.DisplayName) && !spine.DisplayApproximate)
                ? spine : live;
            return new ModelInfo
            {
                Kind = "l2d+", AssetName = name, Live2D = live, Spine = spine,
                DisplayName = pairTitle ?? title.DisplayName,
                DisplayApproximate = pairTitle == null && title.DisplayApproximate,
                JsonPath = live.JsonPath, FolderPath = live.FolderPath, TextureFirstPath = live.TextureFirstPath,
                MotionGroupCount = live.MotionGroupCount, MotionCount = live.MotionCount,
                TextureCount = live.TextureCount + spine.TextureCount, TotalBytes = live.TotalBytes + spine.TotalBytes,
                SearchText = live.SearchText + " 双形态 " + spine.SearchText + " " + name + " " + name.Replace("_", "") + " " + pairTitle
            };
        }

        internal ModelInfo[] Forms;
        // Switching is a capability independent of the renderer and the saved card ID.
        internal bool IsDual { get { return Spine != null || Forms != null; } }

        internal static ModelInfo CombineForms(ModelInfo first, ModelInfo second)
        {
            var card = (ModelInfo)first.MemberwiseClone();
            card.Forms = new[] { first, second };
            card.TotalBytes += second.TotalBytes;
            card.TextureCount += second.TextureCount;
            card.SearchText += " " + SkinPairs.Label + " " + second.SearchText;
            card.Incomplete |= second.Incomplete;
            return card;
        }

        internal bool ContainsPath(string path)
        {
            if (path==null) return false;
            if (string.Equals(JsonPath,path,StringComparison.OrdinalIgnoreCase)) return true;
            if (Spine!=null) return Spine.ContainsPath(path);
            if (Forms!=null) return Forms.Any(form=>form.ContainsPath(path));
            return LayerFiles!=null && LayerFiles.Contains(path,StringComparer.OrdinalIgnoreCase);
        }
        internal string[] LayerFiles;

        internal string MissingForm;
        internal bool Incomplete;
        internal DateTime Modified;
        public string AssetName { get; set; }
        public string Kind { get; set; }
        public int ImageWidth { get; set; }
        public int ImageHeight { get; set; }
        public string DisplayName { get; set; }
        public bool DisplayApproximate { get; set; }
        public string JsonPath { get; set; }
        public string FolderPath { get; set; }
        public string TextureFirstPath { get; set; }
        public int TextureCount { get; set; }
        public int MotionGroupCount { get; set; }
        public int MotionCount { get; set; }
        public string MocFileName { get; set; }
        public long TotalBytes { get; set; }
        public string NameInJson { get; set; }
        public string SearchText { get; set; }

        internal bool PaintingInteraction;
        internal string DetailKind { get { return PaintingInteraction ? KindLabel + " · 含表情/互动" : KindLabel; } }
        public string KindLabel
        {
            get
            {
                if (Kind == "static") return "静态立绘";
                if (Kind == "face") return "表情差分";
                if (Kind == "spine") return "动态立绘";
                if (Kind == "l2d+") return SkinPairs.Label;
                return "Live2D";
            }
        }
    }

    internal static class ExportRemoval
    {
        private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

        internal sealed class Plan
        {
            internal readonly Dictionary<ModelInfo, string[]> Ready = new Dictionary<ModelInfo, string[]>();
            internal readonly Dictionary<ModelInfo, string> Skipped = new Dictionary<ModelInfo, string>();
            internal readonly string[] Items;

            internal Plan(string root, IEnumerable<ModelInfo> selection)
            {
                foreach (var model in selection.Distinct())
                {
                    // Validate a complete card before admitting either of its forms.
                    try
                    {
                        var paths = (model.Forms ?? new[] { model }).SelectMany(m => Targets(root, m))
                            .Distinct(Paths).OrderBy(p => p, Paths).ToArray();
                        if (paths.Length == 0) throw new IOException("无独立资源路径。");
                        Ready.Add(model, paths);
                    }
                    catch (IOException ex) { Skipped.Add(model, ex.Message); }
                    catch (UnauthorizedAccessException ex) { Skipped.Add(model, ex.Message); }
                }
                Items = Ready.Values.SelectMany(paths => paths).Distinct(Paths).OrderBy(p => p, Paths).ToArray();
            }

            internal void Recheck(string root)
            {
                var current = new Plan(root, Ready.Keys);
                foreach (var entry in Ready)
                {
                    string[] paths;
                    if (!current.Ready.TryGetValue(entry.Key, out paths) ||
                        !entry.Value.SequenceEqual(paths, Paths))
                        throw new IOException("资源已改变，本次未删除。请刷新皮肤库后重试。");
                }
            }
        }

        // Resolve the same layer set as the scanner, never the common parent of two exports.
        public static string[] Targets(string root, ModelInfo selected)
        {
            if (string.IsNullOrWhiteSpace(root) || selected == null || !Directory.Exists(root))
                throw new IOException("请刷新皮肤库后重新选择。");
            root = new DirectoryInfo(root).FullName;
            if (root.Length > Path.GetPathRoot(root).Length) root = root.TrimEnd(Path.DirectorySeparatorChar);
            var entries = selected.Spine == null ? new[] { selected } : new[] { selected.Live2D, selected.Spine };
            var targets = new HashSet<string>(Paths);
            var primaryFiles = new HashSet<string>(Paths);
            var liveFolders = new HashSet<string>(Paths);
            foreach (var entry in entries)
            {
                string file = Path.GetFullPath(entry.JsonPath);
                CheckPath(root, file);
                if (!File.Exists(file)) throw new FileNotFoundException("资源已移动，请刷新皮肤库。", file);
                if (entry.Kind == "static" || entry.Kind == "face")
                {
                    if (!Paths.Equals(Path.GetExtension(file), ".png") ||
                        !AppUtil.IsSameOrInside(file, Path.Combine(root, "PaintingOutput")))
                        throw new IOException("请选择输出目录中的立绘。");
                    targets.Add(file);
                    continue;
                }

                string[] layers = entry.Kind == "spine" ? SkinScanner.SpineLayers(file) : new[] { file };
                foreach (string layer in layers)
                {
                    CheckPath(root, layer);
                    string folder = Path.GetDirectoryName(layer);
                    string category = entry.Kind == "live2d" ? "Live2DOutput" : "SpineOutput";
                    bool managed = InSubfolder(folder, Path.Combine(root, category)) ||
                        InSubfolder(folder, Path.Combine(root, "RawSkinAssets"));
                    bool legacy = entry.Kind == "live2d" && Paths.Equals(Path.GetDirectoryName(folder), root) &&
                        Paths.Equals(Path.GetFileName(folder), entry.AssetName);
                    if ((entry.Kind != "live2d" && entry.Kind != "spine") || (!managed && !legacy) ||
                        Paths.Equals(folder, root) || Paths.Equals(Path.GetFileName(folder), "PaintingOutput") ||
                        Paths.Equals(Path.GetFileName(folder), category) || Paths.Equals(Path.GetFileName(folder), "RawSkinAssets"))
                        throw new IOException("这个模型没有独立的解包目录，请打开资源文件夹检查。");
                    if (entry.Kind == "live2d") liveFolders.Add(folder);
                    primaryFiles.Add(Path.GetFullPath(layer));
                    targets.Add(folder);
                }
            }
            foreach (string folder in targets)
            {
                if (!Directory.Exists(folder)) continue;
                foreach (string item in Directory.EnumerateFileSystemEntries(folder))
                {
                    RejectLink(item);
                    string name = Path.GetFileName(item);
                    if (Directory.Exists(item))
                    {
                        if (Paths.Equals(name, "textures_ai") && liveFolders.Contains(folder))
                        {
                            CheckAiCache(item, Path.Combine(folder, "textures"));
                            continue;
                        }
                        if (!Regex.IsMatch(name, @"^(textures?|motions?|expressions?|VoiceCache|sounds?|physics|[0-9]+)$", RegexOptions.IgnoreCase))
                            throw Shared(item);
                        CheckAssets(item);
                    }
                    else if (!primaryFiles.Contains(item) &&
                        !Regex.IsMatch(name, @"(\.moc3?|\.physics3?\.json|\.pose3?\.json|\.cdi3\.json|\.userdata3\.json|\.motion3\.json|\.exp3\.json|\.interaction\.json|\.atlas(\.txt|\.dat)?|\.png|\.jpg|\.jpeg|\.webp|\.mtn|\.wav|\.ogg)$", RegexOptions.IgnoreCase))
                        throw Shared(item);
                }
            }
            return targets.OrderBy(path => path, Paths).ToArray();
        }

        private static IOException Shared(string path)
        {
            return new IOException("目录内还有其他资源或文件，请打开资源文件夹检查。\n" + path);
        }

        private static void CheckAiCache(string cache, string originals)
        {
            if (!Directory.Exists(originals)) throw Shared(cache);
            RejectLink(originals);
            foreach (string dir in Directory.EnumerateFileSystemEntries(cache))
            {
                RejectLink(dir);
                string name = Path.GetFileName(dir);
                int scale;
                if (!Directory.Exists(dir) || !Regex.IsMatch(name, @"^[1-9][0-9]*x$") ||
                    !int.TryParse(name.Substring(0, name.Length - 1), out scale) || scale < 2)
                    throw Shared(dir);
                foreach (string path in Directory.EnumerateFileSystemEntries(dir))
                {
                    RejectLink(path);
                    string source = Path.Combine(originals, Path.GetFileName(path));
                    if (Directory.Exists(path) || !Paths.Equals(Path.GetExtension(path), ".png") ||
                        !File.Exists(source)) throw Shared(path);
                    RejectLink(source);
                }
            }
        }

        private static void CheckAssets(string folder)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                RejectLink(path);
                if (Directory.Exists(path)) CheckAssets(path);
                else if (!Regex.IsMatch(path, @"(\.png|\.jpe?g|\.webp|\.motion3\.json|\.exp3\.json|\.physics3\.json|\.mtn|\.wav|\.ogg|\.b)$", RegexOptions.IgnoreCase))
                    throw Shared(path);
            }
        }

        private static bool InSubfolder(string folder, string parent)
        {
            return !Paths.Equals(folder, parent) && AppUtil.IsSameOrInside(folder, parent);
        }

        private static void RejectLink(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("资源路径包含链接，请打开资源文件夹检查。\n" + path);
        }

        private static void CheckPath(string root, string file)
        {
            if (!InSubfolder(file, root)) throw new IOException("请刷新当前输出目录后重新选择。");
            RejectLink(file);
            for (var dir = Directory.GetParent(file); dir != null; dir = dir.Parent)
            {
                RejectLink(dir.FullName);
                if (Paths.Equals(dir.Name, "AssetBundles"))
                    throw new IOException("请将解包目录与游戏资源目录分开。");
            }
        }
    }

    public static class ModelScanner
    {
        public static string FormatSize(long bytes)
        {
            double value = bytes;
            if (value < 1024.0) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            value /= 1024.0;
            if (value < 1024.0) return value.ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            value /= 1024.0;
            if (value < 1024.0) return value.ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            value /= 1024.0;
            return value.ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        }

        public static List<ModelInfo> Scan(string root, NameMapping names)
        {
            List<ModelInfo> list = new List<ModelInfo>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return list;
            List<string> files = new List<string>();
            CollectModelFiles(root, files);
            foreach (string f in files)
            {
                try
                {
                    string fileName = Path.GetFileName(f);
                    string assetName;
                    if (fileName.EndsWith(".model3.json", StringComparison.OrdinalIgnoreCase))
                        assetName = fileName.Substring(0, fileName.Length - ".model3.json".Length);
                    else if (fileName.EndsWith(".model.json", StringComparison.OrdinalIgnoreCase))
                        assetName = fileName.Substring(0, fileName.Length - ".model.json".Length);
                    else continue;
                    if (AppUtil.HiddenSkin(assetName)) continue;
                    ModelInfo info = Parse(f, assetName, names);
                    if (info != null) list.Add(info);
                }
                catch { }
            }
            list.Sort(delegate(ModelInfo a, ModelInfo b)
            {
                int c = string.Compare(a.AssetName, b.AssetName, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.JsonPath, b.JsonPath, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static void CollectModelFiles(string dir, List<string> files)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    if (f.EndsWith(".model3.json", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".model.json", StringComparison.OrdinalIgnoreCase))
                        files.Add(f);
                }
            }
            catch { }
            string[] subs;
            try { subs = Directory.GetDirectories(dir); }
            catch { return; }
            foreach (string sub in subs)
            {
                try
                {
                    FileAttributes attrs = File.GetAttributes(sub);
                    if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                }
                catch { continue; }
                CollectModelFiles(sub, files);
            }
        }

        private static object GetValue(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v;
            if (d.TryGetValue(key, out v)) return v;
            foreach (KeyValuePair<string, object> kv in d)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            }
            return null;
        }

        private static ModelInfo Parse(string jsonPath, string assetName, NameMapping names)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(jsonPath, Encoding.UTF8));
            if (root == null) return null;
            Dictionary<string, object> refs = root;
            Dictionary<string, object> fileRefs = GetValue(root, "FileReferences") as Dictionary<string, object>;
            if (fileRefs != null) refs = fileRefs;

            ModelInfo info = new ModelInfo();
            info.AssetName = assetName;
            info.Kind = "live2d";
            info.JsonPath = jsonPath;
            info.FolderPath = Path.GetDirectoryName(jsonPath);

            string nameInJson = GetValue(root, "Name") as string;
            info.NameInJson = nameInJson;
            bool approximate = false;
            string rawName = names != null ? names.LookupRaw(assetName, out approximate) : null;
            string display = NameMapping.CleanDisplayName(rawName);
            if (string.IsNullOrEmpty(display) && !string.IsNullOrEmpty(nameInJson) &&
                !string.Equals(nameInJson, assetName, StringComparison.OrdinalIgnoreCase))
            {
                display = nameInJson;
                approximate = false;
            }
            info.DisplayName = display;
            info.DisplayApproximate = approximate;

            string moc = GetValue(refs, "Moc") as string;
            if (string.IsNullOrEmpty(moc)) moc = GetValue(refs, "model") as string;
            info.MocFileName = moc != null ? Path.GetFileName(moc.Replace('\\', '/')) : "";

            int textureCount = 0;
            string firstTexture = null;
            IList textures = GetValue(refs, "Textures") as IList;
            if (textures != null)
            {
                string folderRoot = Path.GetFullPath(info.FolderPath).TrimEnd('\\') + Path.DirectorySeparatorChar;
                foreach (object o in textures)
                {
                    string rel = o as string;
                    if (rel == null) continue;
                    textureCount++;
                    {
                        try
                        {
                            string full = Path.GetFullPath(Path.Combine(info.FolderPath, rel.Replace('/', Path.DirectorySeparatorChar)));
                            if (full.StartsWith(folderRoot, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                            {
                                if (firstTexture == null) firstTexture = full;
                            }
                            else info.Incomplete = true;
                        }
                        catch { info.Incomplete = true; }
                    }
                }
            }
            info.Incomplete |= textureCount == 0 || string.IsNullOrEmpty(moc) || !File.Exists(Path.Combine(info.FolderPath, moc ?? ""));
            info.TextureCount = textureCount;
            info.TextureFirstPath = firstTexture;

            Dictionary<string, object> motions = GetValue(refs, "Motions") as Dictionary<string, object>;
            if (motions != null)
            {
                info.MotionGroupCount = motions.Count;
                int motionCount = 0;
                foreach (KeyValuePair<string, object> kv in motions)
                {
                    IList arr = kv.Value as IList;
                    motionCount += arr != null ? arr.Count : 1;
                    if(arr!=null) foreach(object raw in arr)
                    {
                        var item=raw as Dictionary<string,object>;
                        var file=item==null ? null : GetValue(item,"File") as string;
                        if(!string.IsNullOrEmpty(file))
                        {
                            try
                            {
                                string path=Path.GetFullPath(Path.Combine(info.FolderPath,file));
                                if(!AppUtil.IsSameOrInside(path,info.FolderPath) || !File.Exists(path)) info.Incomplete=true;
                            }
                            catch { info.Incomplete=true; }
                        }
                    }
                }
                info.MotionCount = motionCount;
            }

            info.TotalBytes = DirectorySize(info.FolderPath);
            info.SearchText = ((info.AssetName ?? "") + " " + rawName + " " + (info.DisplayName ?? "") + " " + (info.FolderPath ?? "") + " " + (info.MocFileName ?? "") + " " + info.KindLabel).ToLowerInvariant();
            return info;
        }

        private static long DirectorySize(string dir)
        {
            long total = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(f).Length; }
                    catch { }
                }
            }
            catch { }
            return total;
        }
    }

    public static class SkinScanner
    {
        private static readonly Regex FaceNameRegex = new Regex(@"^(?<base>.+)_face_(?<expr>[^\\/]+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static List<ModelInfo> Scan(string root, NameMapping names)
        {
            List<ModelInfo> list = ModelScanner.Scan(root, names);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return list;
            ScanPaintings(root, names, list);
            var pairs=SkinPairs.Load(AppConfig.Load().GalleryData);
            ScanSkeletons(Path.Combine(root, "SpineOutput"), names, list,pairs);
            ScanSkeletons(Path.Combine(root, "RawSkinAssets"), names, list,pairs);
            pairs.MergeLive(list,
                list.Where(m => m.Kind == "live2d" && m.JsonPath.EndsWith(".model3.json", StringComparison.OrdinalIgnoreCase)),
                list.Where(m => m.Kind == "spine"), m => m.AssetName, ModelInfo.Pair);
            foreach (var entry in list)
            {
                if ((entry.Kind=="live2d" || entry.Kind=="spine") && entry.Forms==null)
                {
                    entry.MissingForm=pairs.MissingPartner(entry.AssetName,entry.Kind=="live2d");
                    if(entry.MissingForm!=null)
                    {
                        string title=SkinPairs.Title(entry.AssetName);
                        if(title!=null) { entry.DisplayName=title; entry.DisplayApproximate=false; }
                        entry.SearchText+=" 缺另一形态 "+entry.MissingForm+" "+title;
                    }
                }
                if (entry.Spine != null) entry.Incomplete = entry.Live2D.Incomplete || entry.Spine.Incomplete;
                try { entry.Modified = File.GetLastWriteTimeUtc(entry.JsonPath); } catch { }
            }
            list.Sort(delegate(ModelInfo a, ModelInfo b)
            {
                int c = string.Compare(a.AssetName, b.AssetName, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                c = string.Compare(a.DisplayName ?? "", b.DisplayName ?? "", StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.JsonPath, b.JsonPath, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        public static string Describe(List<ModelInfo> items)
        {
            int paintings = 0, faces = 0, spine = 0, live = 0, plus = 0;
            foreach (ModelInfo item in items)
            {
                if (item.IsDual) { plus++; continue; }
                switch (item.Kind)
                {
                    case "static": paintings++; break;
                    case "face": faces++; break;
                    case "spine": spine++; break;
                    case "live2d": live++; break;
                }
            }
            return string.Format("输出目录共 {0} 项    静态立绘 {1}    表情 {2}    Spine {3}    Live2D {4}    双形态 {5}",
                items.Count, paintings, faces, spine, live, plus);
        }

        private static void ScanPaintings(string root, NameMapping names, List<ModelInfo> list)
        {
            string dir = Path.Combine(root, "PaintingOutput");
            if (!Directory.Exists(dir)) return;
            List<string> files = CollectFiles(dir, "*.png");
            var variations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string png in files)
            {
                var match = FaceNameRegex.Match(Path.GetFileNameWithoutExtension(png));
                if (match.Success) variations.Add(Path.Combine(Path.GetDirectoryName(png), match.Groups["base"].Value));
            }
            foreach (string file in files)
            {
                try
                {
                    string fileName = Path.GetFileNameWithoutExtension(file);
                    if (Path.GetDirectoryName(file).Substring(dir.Length).Split(Path.DirectorySeparatorChar)
                        .Any(part => part.EndsWith("_faces", StringComparison.OrdinalIgnoreCase))) continue;
                    if (AppUtil.HiddenSkin(fileName)) continue;
                    Match m = FaceNameRegex.Match(fileName);
                    bool isFace = m.Success;
                    string baseName = isFace ? m.Groups["base"].Value : fileName;
                    string expression = isFace ? m.Groups["expr"].Value : "";
                    bool approximate = false;
                    string rawName = names != null ? names.LookupRaw(baseName, out approximate) : null;
                    string display = NameMapping.CleanDisplayName(rawName);
                    if (isFace)
                    {
                        if (!string.IsNullOrEmpty(display)) display = display + "【表情 " + expression + "】";
                        else { display = baseName + "【表情 " + expression + "】"; approximate = true; }
                    }

                    ModelInfo info = new ModelInfo();
                    info.AssetName = fileName;
                    info.Kind = isFace ? "face" : "static";
                    info.PaintingInteraction = !isFace && (File.Exists(Path.ChangeExtension(file, ".painting-meta.json")) ||
                        variations.Contains(Path.Combine(Path.GetDirectoryName(file), fileName)));
                    info.DisplayName = display;
                    info.DisplayApproximate = approximate;
                    info.JsonPath = file;
                    info.FolderPath = Path.GetDirectoryName(file);
                    info.TextureFirstPath = file;
                    info.TextureCount = 1;
                    info.MocFileName = "";
                    info.TotalBytes = new FileInfo(file).Length;
                    int w, h;
                    if (!TryReadPngSize(file, out w, out h)) continue;
                    info.ImageWidth = w;
                    info.ImageHeight = h;
                    info.SearchText = ((info.AssetName ?? "") + " " + rawName + " " + (info.DisplayName ?? "") + " " + info.KindLabel + " " + (info.FolderPath ?? "")).ToLowerInvariant();
                    list.Add(info);
                }
                catch { }
            }
        }

        internal static string SpineName(string file)
        {
            string name = Path.GetFileName(file);
            return name.EndsWith(".skel.dat", StringComparison.OrdinalIgnoreCase)
                ? name.Substring(0, name.Length - ".skel.dat".Length) : Path.GetFileNameWithoutExtension(name);
        }

        private static bool HasAtlas(string stem)
        {
            return File.Exists(stem + ".atlas") || File.Exists(stem + ".atlas.txt") || File.Exists(stem + ".atlas.dat");
        }

        // Draw back to front. Some exports put the character on T and omit M.
        internal static string[] SpineLayers(string file)
        {
            string folder = Path.GetDirectoryName(file);
            string name = SpineName(file);
            string extension = Path.GetFileName(file).Substring(name.Length);
            bool nested = string.Equals(Path.GetFileName(folder), name, StringComparison.OrdinalIgnoreCase);
            string parent = nested ? Path.GetDirectoryName(folder) : folder;
            if (string.IsNullOrEmpty(parent)) return new[] { file };
            // The extractor nests each skeleton in <bundle>/<stem>/<stem>. Only
            // include extra canvases when the parent is the exact bundle name.
            string bundle = nested ? Path.GetFileName(parent) : null;
            if (!string.IsNullOrEmpty(bundle) && new[] { "", "B", "B2", "M", "T" }.Any(
                suffix => string.Equals(name,bundle+suffix,StringComparison.OrdinalIgnoreCase)))
            {
                var canvases = new List<string>();
                foreach (string suffix in new[] { "B", "B2", "M", "", "T" })
                {
                    string layer = bundle + suffix;
                    string stem = Path.Combine(parent,layer,layer);
                    if (File.Exists(stem + extension) && HasAtlas(stem)) canvases.Add(stem + extension);
                }
                if (canvases.Count >= 4 && canvases.Contains(file,StringComparer.OrdinalIgnoreCase) &&
                    canvases.Any(p=>SpineName(p).Equals(bundle+"M",StringComparison.OrdinalIgnoreCase)) &&
                    canvases.Any(p=>SpineName(p).Equals(bundle+"B",StringComparison.OrdinalIgnoreCase)) &&
                    canvases.Any(p=>SpineName(p).Equals(bundle+"T",StringComparison.OrdinalIgnoreCase)))
                    return canvases.ToArray();
            }
            if (name.Length < 2 || "BMT".IndexOf(char.ToUpperInvariant(name[name.Length - 1])) < 0)
                return new[] { file };
            string prefix = name.Substring(0, name.Length - 1);
            var result = new List<string>();
            foreach (string suffix in new[] { "B", "M", "T" })
            {
                string layer = prefix + suffix;
                string dir = nested ? Path.Combine(parent, layer) : parent;
                string stem = Path.Combine(dir, layer);
                string path = stem + extension;
                bool skeleton = File.Exists(path);
                bool atlas = HasAtlas(stem);
                if (suffix == "M" && !skeleton && !atlas)
                {
                    // Avoid pairing unrelated names ending in b/t in a shared directory.
                    if (string.Equals(Path.GetFileName(parent), prefix, StringComparison.OrdinalIgnoreCase) ||
                        Regex.IsMatch(prefix, @"_[0-9]+$")) continue;
                }
                if (!skeleton || !atlas) return new[] { file };
                result.Add(path);
            }
            return result.ToArray();
        }

        internal static string SpinePrimary(string[] layers)
        {
            if (layers.Length >= 4)
            {
                string bundle = Directory.GetParent(Path.GetDirectoryName(layers[0])).Name;
                return layers.First(p=>SpineName(p).Equals(bundle+"M", StringComparison.OrdinalIgnoreCase));
            }
            if (layers.Length == 3) return layers[1];
            // Keep using the existing interaction profile and its voice cache.
            if (layers.Length == 2 && !File.Exists(layers[0] + ".interaction.json") &&
                File.Exists(layers[1] + ".interaction.json")) return layers[1];
            return layers[0];
        }

        private static void ScanSkeletons(string dir, NameMapping names, List<ModelInfo> list, SkinPairs pairs)
        {
            if (!Directory.Exists(dir)) return;
            List<string> files = CollectFiles(dir, "*");
            Dictionary<string, string> best = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> scores = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                try
                {
                    string lower = file.ToLowerInvariant();
                    bool isSkeleton = lower.EndsWith(".skel") || lower.EndsWith(".skel.dat");
                    bool isJson = false;
                    if (!isSkeleton && lower.EndsWith(".json")) isJson = LooksLikeSpineJson(file);
                    if (!isSkeleton && !isJson) continue;

                    string baseName = SpineName(file);
                    string folder = Path.GetDirectoryName(file);
                    if (AppUtil.HiddenSkin(baseName) || AppUtil.HiddenSkin(Path.GetFileName(folder))) continue;
                    string key = (folder ?? "") + "|" + baseName;
                    int score = isSkeleton ? 2 : 1;
                    int oldScore;
                    if (!scores.TryGetValue(key, out oldScore) || score > oldScore)
                    {
                        scores[key] = score;
                        best[key] = file;
                    }
                }
                catch { }
            }

            var scanned = new List<ModelInfo>();
            foreach (string file in best.Values)
            {
                try
                {
                    string fileName = Path.GetFileName(file);
                    string baseName = SpineName(file);
                    string[] layers = SpineLayers(file);
                    if (layers.Length > 1)
                    {
                        if (!string.Equals(file, SpinePrimary(layers), StringComparison.OrdinalIgnoreCase)) continue;
                        baseName = baseName.Substring(0, baseName.Length - 1);
                    }
                    string folder = Path.GetDirectoryName(file);
                    string[] pngs = new string[0];
                    try { pngs = Directory.GetFiles(folder, "*.png"); } catch { }
                    string preview = null;
                    foreach (string png in pngs)
                    {
                        if (string.Equals(Path.GetFileNameWithoutExtension(png), baseName, StringComparison.OrdinalIgnoreCase))
                        {
                            preview = png;
                            break;
                        }
                    }
                    if (preview == null)
                    {
                        foreach (string png in pngs)
                        {
                            if (Path.GetFileNameWithoutExtension(png).StartsWith(baseName, StringComparison.OrdinalIgnoreCase))
                            {
                                preview = png;
                                break;
                            }
                        }
                    }
                    if (preview == null && pngs.Length > 0)
                    {
                        long largest = -1;
                        foreach (string png in pngs)
                        {
                            try
                            {
                                long len = new FileInfo(png).Length;
                                if (len > largest) { largest = len; preview = png; }
                            }
                            catch { }
                        }
                    }

                    bool approximate = false;
                    string rawName = names != null ? names.LookupRaw(baseName, out approximate) : null;
                    string display = NameMapping.CleanDisplayName(rawName);
                    ModelInfo info = new ModelInfo();
                    info.AssetName = baseName;
                    info.Kind = "spine";
                    info.LayerFiles = layers;
                    info.DisplayName = display;
                    info.DisplayApproximate = approximate;
                    info.JsonPath = file;
                    info.FolderPath = folder;
                    info.TextureFirstPath = preview;
                    info.Incomplete = preview == null || !Directory.EnumerateFiles(folder, "*.atlas*").Any();
                    info.TextureCount = pngs.Length;
                    info.MocFileName = fileName;
                    info.TotalBytes = DirectorySize(folder);
                    if (layers.Length > 1)
                    {
                        info.MocFileName = layers.Length >= 4 ? layers.Length + " 层合成" : layers.Length == 2 ? "B + T（双层合成）" : "B + M + T（三层合成）";
                        foreach (string layer in layers)
                        {
                            string layerDir = Path.GetDirectoryName(layer);
                            if (string.Equals(layerDir, folder, StringComparison.OrdinalIgnoreCase)) continue;
                            info.TotalBytes += DirectorySize(layerDir);
                            int count = Directory.GetFiles(layerDir, "*.png").Length;
                            info.TextureCount += count;
                            if (count == 0) info.Incomplete = true;
                        }
                    }
                    if (preview != null)
                    {
                        int w, h;
                        TryReadPngSize(preview, out w, out h);
                        info.ImageWidth = w;
                        info.ImageHeight = h;
                    }
                    info.SearchText = ((info.AssetName ?? "") + " " + rawName + " " + (info.DisplayName ?? "") + " " + info.KindLabel + " " + (info.FolderPath ?? "") + " " + (info.MocFileName ?? "")).ToLowerInvariant();
                    if (layers.Length > 1) info.SearchText += " " + string.Join(" ", layers.Select(SpineName)).ToLowerInvariant();
                    scanned.Add(info);
                }
                catch { }
            }
            // A switch effect can have its own skeleton and atlas. Only suppress
            // <bundle>/<bundle>_change when its paired main skeleton was scanned.
            var folders = new HashSet<string>(scanned.Select(m => m.FolderPath), StringComparer.OrdinalIgnoreCase);
            scanned.RemoveAll(effect => {
                const string suffix = "_change";
                if (!effect.AssetName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return false;
                string key = effect.AssetName.Substring(0, effect.AssetName.Length - suffix.Length);
                var folder = new DirectoryInfo(effect.FolderPath);
                var eq = StringComparer.OrdinalIgnoreCase;
                return folder.Parent != null && eq.Equals(folder.Name, effect.AssetName) &&
                    eq.Equals(folder.Parent.Name, key) && pairs.Partner(key) != null &&
                    folders.Contains(Path.Combine(folder.Parent.FullName, key));
            });
            // Restrict shape pairing to sibling exports within the same source.
            foreach (var group in scanned.GroupBy(ExportParent,StringComparer.OrdinalIgnoreCase))
            {
                var entries = group.ToList();
                pairs.MergeSpine(entries,entries,m=>m.AssetName,
                    (m,title)=>{ m.DisplayName=title; m.DisplayApproximate=false; m.SearchText+=" "+title.ToLowerInvariant(); },
                    ModelInfo.CombineForms);
                list.AddRange(entries);
            }
        }

        private static string ExportParent(ModelInfo item)
        {
            var folder = new DirectoryInfo(item.FolderPath);
            if (folder.Parent!=null && folder.Parent.Name.Equals(item.AssetName,StringComparison.OrdinalIgnoreCase))
                folder = folder.Parent;
            return folder.Name.Equals(item.AssetName,StringComparison.OrdinalIgnoreCase) && folder.Parent!=null
                ? folder.Parent.FullName : folder.FullName;
        }

        private static bool LooksLikeSpineJson(string file)
        {
            try
            {
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
                {
                    char[] buffer = new char[8192];
                    int read = sr.Read(buffer, 0, buffer.Length);
                    string head = new string(buffer, 0, read).ToLowerInvariant();
                    return head.IndexOf("\"skeleton\"", StringComparison.Ordinal) >= 0 &&
                           (head.IndexOf("\"bones\"", StringComparison.Ordinal) >= 0 ||
                            head.IndexOf("\"slots\"", StringComparison.Ordinal) >= 0);
                }
            }
            catch { return false; }
        }

        private static List<string> CollectFiles(string dir, string pattern)
        {
            List<string> files = new List<string>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return files;
            CollectFilesRecursive(dir, pattern, files);
            return files;
        }

        private static void CollectFilesRecursive(string dir, string pattern, List<string> files)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir, pattern)) files.Add(f);
            }
            catch { }
            string[] subs;
            try { subs = Directory.GetDirectories(dir); } catch { return; }
            foreach (string sub in subs)
            {
                try
                {
                    FileAttributes attrs = File.GetAttributes(sub);
                    if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                }
                catch { continue; }
                CollectFilesRecursive(sub, pattern, files);
            }
        }

        private static long DirectorySize(string dir)
        {
            long total = 0;
            if (string.IsNullOrEmpty(dir)) return total;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }
            return total;
        }

        private static bool TryReadPngSize(string path, out int width, out int height)
        {
            width = 0;
            height = 0;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] b = new byte[24];
                    int read = 0;
                    while (read < b.Length)
                    {
                        int n = fs.Read(b, read, b.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (read < 24) return false;
                    if (b[0] != 0x89 || b[1] != 0x50 || b[2] != 0x4E || b[3] != 0x47 ||
                        b[4] != 0x0D || b[5] != 0x0A || b[6] != 0x1A || b[7] != 0x0A) return false;
                    if (b[12] != 0x49 || b[13] != 0x48 || b[14] != 0x44 || b[15] != 0x52) return false;
                    width = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
                    height = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
                    return width > 0 && height > 0;
                }
            }
            catch { return false; }
        }
    }

    public sealed class ExtractOptions
    {
        public string Input { get; set; }
        public string Output { get; set; }
        public string CliPath { get; set; }
        public string Scope { get; set; }
        public bool ExtractFaces { get; set; }
        public string GroupOption { get; set; }
        public bool SearchByFilename { get; set; }
        public bool Overwrite { get; set; }
        public bool ForceBezier { get; set; }
        public bool AnimationClip { get; set; }

        internal SkinRequest Selection { get; set; }

        public ExtractOptions()
        {
            Scope = ExtractScopes.AllSkins;
            GroupOption = "modelName";
        }
    }

    public sealed class ExtractionResult
    {
        public int ExitCode { get; set; }
        public bool Cancelled { get; set; }
        public string Error { get; set; }
        public List<string> Warnings { get; set; }

        public ExtractionResult()
        {
            Warnings = new List<string>();
        }

        public bool Success
        {
            get { return !Cancelled && Error == null && ExitCode == 0; }
        }
    }

    public sealed class Extractor
    {
        private volatile bool _cancelRequested;
        private readonly CancellationTokenSource _transfer = new CancellationTokenSource();
        private readonly object _procLock = new object();
        private Process _proc;
        private static readonly Regex ProgressOnlyRegex = new Regex(@"^\s*(\[\d{1,3}%\]\s*)+$", RegexOptions.Compiled);
        private static readonly Regex LeadingProgressRegex = new Regex(@"^\s*(\[\d{1,3}%\]\s*)+", RegexOptions.Compiled);

        public void Cancel()
        {
            _cancelRequested = true;
            _transfer.Cancel();
            Process p;
            lock (_procLock) { p = _proc; }
            if (p != null)
            {
                try { if (!p.HasExited) p.Kill(); }
                catch { }
            }
        }

        public ExtractionResult Run(ExtractOptions opt, Action<string> log, Action<string> status)
        {
            DateTime started = DateTime.Now;
            ExtractionResult result;
            string tempDir = null;
            try
            {
                result = Execute(opt, log, status, ref tempDir);
            }
            catch (OperationCanceledException)
            {
                result = new ExtractionResult { Cancelled = true };
            }
            catch (Exception ex)
            {
                result = new ExtractionResult();
                result.Error = "解包过程出现未预期的错误：" + ex.Message;
            }
            finally
            {
                if (tempDir != null) TryDeleteDirectory(tempDir, log);
                if (log != null)
                {
                    double seconds = (DateTime.Now - started).TotalSeconds;
                    log(string.Format(CultureInfo.InvariantCulture, "[耗时] {0:0.0} 秒", seconds));
                }
            }
            return result;
        }

        private ExtractionResult Execute(ExtractOptions opt, Action<string> log, Action<string> status, ref string tempDir)
        {
            ExtractionResult result = new ExtractionResult();
            if (opt == null) { result.Error = "缺少解包参数。"; return result; }
            string input, output, cli;
            try
            {
                input = opt.Selection == null ? Path.GetFullPath(opt.Input) : null;
                output = Path.GetFullPath(opt.Output);
                cli = AppPaths.ResolveCli(opt.CliPath);
            }
            catch (Exception ex) { result.Error = "路径无效：" + ex.Message; return result; }
            if (opt.Selection != null)
            {
                var request = opt.Selection;
                if (request.Files.Count == 0) return new ExtractionResult { Error = "请先勾选皮肤。" };
                if (!request.Source.Remote && AppUtil.IsSameOrInside(output, request.Source.Root) &&
                    request.Files.Any(f => AppUtil.IsSameOrInside(output, Path.Combine(request.Source.Root, f.Category))))
                    return new ExtractionResult { Error = "请选择皮肤资源分类目录以外的输出位置。" };
            }
            if (_cancelRequested) { result.Cancelled = true; return result; }
            try { Directory.CreateDirectory(output); }
            catch (Exception ex) { result.Error = "无法创建输出目录：" + output + "\n" + ex.Message; return result; }

            if (opt.Selection != null)
            {
                var request = opt.Selection;
                try { tempDir = CreateWorkDirectory(output, "selected", log); }
                catch (Exception ex) { result.Error = "无法创建临时工作目录：" + ex.Message; return result; }
                input = Path.Combine(tempDir, "AssetBundles");
                if (log != null) log("[查找] " + request.Source + "，按选择读取 " + request.Files.Count + " 个文件。");
                request.Prepare(input, _transfer.Token, status);
            }
            if (!File.Exists(input) && !Directory.Exists(input)) { result.Error = "输入路径不存在：" + input; return result; }
            if (Directory.Exists(input) && AppUtil.IsSameOrInside(output, input)) { result.Error = "输出目录不能位于输入目录内部，请选择其他输出目录。"; return result; }
            if (_cancelRequested) { result.Cancelled = true; return result; }

            string runInput = input;
            if (File.Exists(input))
            {
                string ext = Path.GetExtension(input).ToLowerInvariant();
                if (ext == ".7z" || ext == ".rar")
                {
                    result.Error = "暂不支持 .7z / .rar 压缩包，请先手动解压后选择解压出的文件夹。";
                    return result;
                }
                if (ext == ".apk" || ext == ".zip")
                {
                    try { tempDir = CreateWorkDirectory(output, "extract", log); }
                    catch (Exception ex) { result.Error = "无法创建临时解压目录：" + ex.Message; return result; }
                    if (log != null) log("[信息] 检测到压缩包，先解压到临时目录：" + input);
                    string err = ExtractArchive(input, tempDir, log, status);
                    if (_cancelRequested) { result.Cancelled = true; return result; }
                    if (err != null) { result.Error = err; return result; }
                    runInput = tempDir;
                }
            }

            if (ExtractScopes.IsAllSkins(opt.Scope))
                return RunAllSkins(cli, runInput, output, opt, log, status);

            AssetLayout layout = AssetLayout.Discover(runInput);
            if (!layout.IsFile && layout.SelectedCategory == null && layout.Live2DDir != null)
                return RunLiveFolders(cli, layout, output, opt, log, status);
            else if (layout.HasAnyCategory && layout.Live2DDir == null)
                return new ExtractionResult { Error = "所选资源中没有 live2d 目录，请选择“全部皮肤”或指定 Live2D 资源。" };

            return RunCli(cli, runInput, output, opt, log, status);
        }

        private static List<string> BuildArguments(string input, string output, ExtractOptions opt)
        {
            List<string> a = new List<string>();
            a.Add(QuoteArg(input));
            a.Add("-m"); a.Add("live2d");
            a.Add("-o"); a.Add(QuoteArg(output));
            string group = opt.GroupOption;
            if (group != "container" && group != "fileName" && group != "modelName") group = "modelName";
            a.Add("--l2d-group-option"); a.Add(group);
            if (opt.SearchByFilename) a.Add("--l2d-search-by-filename");
            if (opt.AnimationClip) { a.Add("--l2d-motion-mode"); a.Add("animationClip"); }
            if (opt.ForceBezier) a.Add("--l2d-force-bezier");
            if (opt.Overwrite) a.Add("-r");
            a.Add("--log-level"); a.Add("info");
            a.Add("--log-output"); a.Add("console");
            return a;
        }

        private static List<string> BuildExportArguments(string input, string output, string types, string group, bool overwrite)
        {
            List<string> a = new List<string>();
            a.Add(QuoteArg(input));
            a.Add("-m"); a.Add("export");
            a.Add("-t"); a.Add(types);
            a.Add("-o"); a.Add(QuoteArg(output));
            string g = group;
            if (g != "none" && g != "type" && g != "container" && g != "containerFull" && g != "fileName" && g != "sceneHierarchy") g = "fileName";
            a.Add("-g"); a.Add(g);
            if (overwrite) a.Add("-r");
            a.Add("--log-level"); a.Add("info");
            a.Add("--log-output"); a.Add("console");
            return a;
        }

        public static string QuoteArg(string arg)
        {
            if (arg == null) arg = "";
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { backslashes++; continue; }
                if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                    continue;
                }
                if (backslashes > 0) { sb.Append('\\', backslashes); backslashes = 0; }
                sb.Append(c);
            }
            if (backslashes > 0) sb.Append('\\', backslashes * 2);
            sb.Append('"');
            return sb.ToString();
        }

        private ExtractionResult RunCli(string cli, string input, string output, ExtractOptions opt, Action<string> log, Action<string> status)
        {
            if (!File.Exists(cli))
                return new ExtractionResult { Error = "找不到 AssetStudioModCLI.exe，请在设置中选择有效路径。" };

            List<string> args = BuildArguments(input, output, opt);
            bool stripped;
            ExtractionResult result = ExportLive2D(cli, args, output, log, status, out stripped);
            if (!stripped || result.Cancelled || _cancelRequested) return result;

            // A current client can omit the serialized Unity version even inside a valid UnityFS file.
            const string fallback = "2022.3.62f3";
            if (log != null) log("[兼容] 资源省略了 Unity 版本，正在使用 " + fallback + " 重新读取 Live2D 模型。");
            if (status != null) status("正在以兼容模式读取 Live2D…");
            args.Add("--unity-version");
            args.Add(fallback);
            ExtractionResult retry = ExportLive2D(cli, args, output, log, status, out stripped);
            if (retry.Cancelled) return retry;
            if (result.Success && !retry.Success)
            {
                result.Warnings.Add("部分 Live2D 包缺少版本信息，兼容模式读取失败。请查看运行日志。");
                return result;
            }
            return retry;
        }

        private ExtractionResult ExportLive2D(string cli, List<string> args, string output, Action<string> log,
            Action<string> status, out bool stripped)
        {
            bool missingVersion = false, noUnityFiles = false;
            int completed = -1, total = 0, bindingWarnings = 0;
            var bindings = new SortedDictionary<string, SortedSet<int>>(StringComparer.Ordinal);
            var bindingPattern = new Regex(@"""([^""]+)"" read fail on binding (\d+)$", RegexOptions.IgnoreCase);
            Func<string, string> filter = delegate(string line)
            {
                if (line.IndexOf("Unity version has been stripped", StringComparison.OrdinalIgnoreCase) >= 0)
                    missingVersion = true;
                if (line.IndexOf("No Unity file can be loaded", StringComparison.OrdinalIgnoreCase) >= 0)
                    noUnityFiles = true;
                if (line.IndexOf("read fail on binding", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Match warning = bindingPattern.Match(line);
                    int index;
                    if (warning.Success && int.TryParse(warning.Groups[2].Value, out index))
                    {
                        lock (bindings)
                        {
                            string name = warning.Groups[1].Value;
                            SortedSet<int> indices;
                            if (!bindings.TryGetValue(name, out indices))
                                bindings.Add(name, indices = new SortedSet<int>());
                            indices.Add(index);
                            bindingWarnings++;
                        }
                        return null;
                    }
                }
                if (line.IndexOf("models were not found", StringComparison.OrdinalIgnoreCase) >= 0)
                    completed = 0;
                Match m = Regex.Match(line, @"Finished exporting \[(\d+)/(\d+)\] Live2D", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    int.TryParse(m.Groups[1].Value, out completed);
                    int.TryParse(m.Groups[2].Value, out total);
                }
                return line;
            };
            ExtractionResult result = RunProcess(cli, args, null, "AssetStudioModCLI", log, status, filter, false);
            stripped = missingVersion;
            if (bindingWarnings > 0 && log != null)
            {
                log("[提示] Live2D 转换有 " + bindingWarnings + " 条绑定警告，已按动作名合并为 " +
                    bindings.Count + " 组。未匹配的轨道可能缺失，请核对以下动作。");
                foreach (var group in bindings)
                    log("[绑定] " + group.Key + " · 编号 " + string.Join(", ", group.Value));
            }
            if (!result.Success) return result;
            if (missingVersion && completed <= 0)
                result.Error = "无法识别资源的 Unity 版本，请查看运行日志。";
            else if (noUnityFiles && completed <= 0)
                result.Error = "未能读取 Unity 资源包。请在自动查找中选择 Live2D 类型的原始资源。";
            else if (completed == 0)
                result.Error = "资源中未识别到 Live2D 模型。请在自动查找中选择 Live2D 类型。";
            else if (completed > 0 && completed < total)
                result.Warnings.Add("Live2D 导出 " + completed + "/" + total + "，详见运行日志。");
            else if (completed < 0 && ModelScanner.Scan(output, null).Count == 0)
                result.Error = "没有找到 Live2D 模型文件，请检查输入资源。";
            return result;
        }

        private ExtractionResult RunProcess(string exe, List<string> args, string workingDir, string label, Action<string> log, Action<string> status, Func<string, string> lineFilter, bool pythonEnvironment)
        {
            ExtractionResult result = new ExtractionResult();
            if (_cancelRequested) { result.Cancelled = true; return result; }
            if (log != null) log("[命令] " + label + "：" + Path.GetFileName(exe) + " " + string.Join(" ", args.ToArray()));

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.Arguments = string.Join(" ", args.ToArray());
            string cliDir = workingDir;
            if (string.IsNullOrEmpty(cliDir)) cliDir = Path.GetDirectoryName(exe);
            psi.WorkingDirectory = !string.IsNullOrEmpty(cliDir) ? cliDir : AppPaths.BaseDir;
            if (pythonEnvironment)
            {
                psi.EnvironmentVariables["PYTHONUTF8"] = "1";
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                psi.EnvironmentVariables["PYTHONDONTWRITEBYTECODE"] = "1";
            }
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            Process proc = new Process();
            proc.StartInfo = psi;
            proc.EnableRaisingEvents = false;

            string lastLine = null;
            int duplicateCount = 0;
            object lineLock = new object();
            DataReceivedEventHandler handler = delegate(object sender, DataReceivedEventArgs e)
            {
                string raw = e.Data;
                if (raw == null) return;
                string line = raw.TrimEnd();
                if (line.Length == 0) return;
                if (ProgressOnlyRegex.IsMatch(line)) return;
                line = LeadingProgressRegex.Replace(line, "");
                if (line.Length == 0) return;
                if (line.Length > 2000) line = line.Substring(0, 2000) + "\u2026";
                if (lineFilter != null)
                {
                    line = lineFilter(line);
                    if (string.IsNullOrEmpty(line)) return;
                }
                lock (lineLock)
                {
                    if (string.Equals(line, lastLine, StringComparison.Ordinal))
                    {
                        duplicateCount++;
                        return;
                    }
                    if (lastLine != null && duplicateCount > 0 && log != null)
                        log("    （上一条重复 " + duplicateCount + " 次）");
                    duplicateCount = 0;
                    lastLine = line;
                }
                if (log != null) log(line);
                if (status != null && !line.StartsWith("[Warning]", StringComparison.Ordinal)) status(line);
            };
            proc.OutputDataReceived += handler;
            proc.ErrorDataReceived += handler;

            lock (_procLock) { _proc = proc; }
            try
            {
                if (_cancelRequested) { result.Cancelled = true; return result; }
                try { proc.Start(); }
                catch (Exception ex)
                {
                    string hint = pythonEnvironment
                        ? "\n请确认 tools\\PaintingRuntime 与 tools\\PaintingExtractor 文件完整。"
                        : "\n请确认内置工具文件完整，并且系统已安装 .NET Framework 4.8。";
                    result.Error = "无法启动 " + label + "：" + ex.Message + hint;
                    return result;
                }
                if (_cancelRequested) { try { if (!proc.HasExited) proc.Kill(); } catch { } }
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                proc.WaitForExit();
                proc.WaitForExit();
                lock (lineLock)
                {
                    if (lastLine != null && duplicateCount > 0 && log != null)
                        log("    （上一条重复 " + duplicateCount + " 次）");
                }
                result.ExitCode = proc.ExitCode;
                result.Cancelled = _cancelRequested;
                return result;
            }
            finally
            {
                lock (_procLock) { if (ReferenceEquals(_proc, proc)) _proc = null; }
                try { proc.Dispose(); } catch { }
            }
        }

        private ExtractionResult RunLiveFolders(string cli, AssetLayout layout, string output, ExtractOptions opt,
            Action<string> log, Action<string> status)
        {
            var first = RunCli(cli, layout.FilePath ?? layout.Live2DDir, output, opt, log, status);
            if (first.Cancelled || layout.AdditionalLive2DDir == null) return first;
            var second = RunCli(cli, layout.AdditionalLive2DDir, output, opt, log, status);
            if (second.Cancelled) return second;
            var errors = new List<string>();
            var result = new ExtractionResult();
            CollectStage(first, "live2d", errors, result.Warnings);
            CollectStage(second, "l2d", errors, result.Warnings);
            if (errors.Count == 2)
            {
                result.Error = string.Join(Environment.NewLine, errors);
                result.ExitCode = 1;
            }
            else result.Warnings.AddRange(errors);
            return result;
        }

        private ExtractionResult RunAllSkins(string cli, string input, string output, ExtractOptions opt, Action<string> log, Action<string> status)
        {
            AssetLayout layout = AssetLayout.Discover(input);
            if (log != null) log("[信息] 资源目录：" + layout.Root);

            if (!layout.HasAnyCategory)
            {
                if (layout.IsFile) return RunCli(cli, input, output, opt, log, status);
                return RunFallbackSkins(input, cli, output, opt, log, status);
            }

            ExtractionResult result = new ExtractionResult();
            int succeeded = 0;
            List<string> errors = new List<string>();
            if (layout.Live2DDir != null)
            {
                if (log != null) log("[信息] 正在导出 Live2D…");
                ExtractionResult live = RunLiveFolders(cli, layout, output, opt, log, status);
                if (live.Cancelled) return live;
                if (CollectStage(live, "Live2D", errors, result.Warnings)) succeeded++;
            }
            if (layout.SpineDir != null)
            {
                if (log != null) log("[信息] 正在导出 Spine 骨架、图集和贴图…");
                ExtractionResult spine = RunIllustrationHelper(layout, output, opt, true, log, status);
                if (spine.Cancelled) return spine;
                if (CollectStage(spine, "动态立绘", errors, result.Warnings)) succeeded++;
            }
            if (layout.PaintingDir != null)
            {
                if (log != null) log("[信息] 正在重建静态立绘" + (opt.ExtractFaces ? "和表情差分…" : "…"));
                ExtractionResult painting = RunIllustrationHelper(layout, output, opt, false, log, status);
                if (painting.Cancelled) return painting;
                if (CollectStage(painting, "静态立绘", errors, result.Warnings)) succeeded++;
            }
            if (succeeded == 0)
            {
                result.Error = string.Join(Environment.NewLine, errors);
                result.ExitCode = 1;
            }
            else
            {
                result.Warnings.AddRange(errors);
            }
            return result;
        }

        private static bool CollectStage(ExtractionResult result, string label, List<string> errors, List<string> warnings)
        {
            warnings.AddRange(result.Warnings);
            if (result.Success) return true;
            errors.Add(label + "：" + (result.Error ?? ("工具退出码 " + result.ExitCode)));
            return false;
        }

        private ExtractionResult RunFallbackSkins(string input, string cli, string output, ExtractOptions opt, Action<string> log, Action<string> status)
        {
            if (log != null) log("[提示] 未识别到皮肤目录，将尝试 Live2D 和原始资源导出。重建立绘请保留 painting 和同级目录。");
            ExtractionResult live = RunCli(cli, input, output, opt, log, status);
            if (live.Cancelled || !File.Exists(cli)) return live;
            ExtractionResult raw = RunRawStage(cli, input, output, opt, log, status);
            if (raw.Cancelled) return raw;
            if (!raw.Success && !live.Success)
                return new ExtractionResult { Error = "Live2D 和原始资源导出均失败，请检查输入目录和运行日志。" };
            if (!raw.Success) live.Warnings.Add("原始资源导出失败，详见运行日志。");
            if (live.Success) return live;
            raw.Warnings.Add("未识别到 Live2D 模型，请检查 RawSkinAssets 中的原始资源。");
            return raw;
        }

        private ExtractionResult RunRawStage(string cli, string input, string output, ExtractOptions opt, Action<string> log, Action<string> status)
        {
            ExtractionResult result = new ExtractionResult();
            string dir = Path.Combine(output, "RawSkinAssets");
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex)
            {
                result.Error = "无法创建原始资源输出目录：" + dir + "\n" + ex.Message;
                return result;
            }
            if (log != null) log("[信息] 导出其他皮肤资源到：" + dir);
            List<string> args = BuildExportArguments(input, dir, "tex2d,sprite,textAsset,mesh", "fileName", opt.Overwrite);
            bool hasExports = false;
            Func<string, string> filter = delegate(string line)
            {
                if (Regex.IsMatch(line, @"Finished exporting [1-9]\d* asset", RegexOptions.IgnoreCase))
                    hasExports = true;
                return line;
            };
            result = RunProcess(cli, args, null, "AssetStudioModCLI", log, status, filter, false);
            if (result.Success && !hasExports)
                result.Error = "未导出原始资源，请确认所选目录。";
            return result;
        }

        private ExtractionResult RunIllustrationHelper(AssetLayout layout, string output, ExtractOptions opt, bool spine,
            Action<string> log, Action<string> status)
        {
            string label = spine ? "Spine" : "静态立绘";
            string python = AppPaths.PaintingRuntimePath;
            string script = AppPaths.PaintingHelperPath;
            if (!File.Exists(python) || !File.Exists(script))
                return new ExtractionResult { Error = "请检查 tools\\PaintingRuntime 和 tools\\PaintingExtractor 是否完整。" };

            string source = spine ? (layout.FilePath ?? layout.SpineDir) : layout.PaintingDir;
            if (!spine && !Directory.Exists(source))
                return new ExtractionResult { Error = "缺少主立绘目录 painting，请保留完整资源目录。" };

            string outDir = Path.Combine(output, spine ? "SpineOutput" : "PaintingOutput");
            List<string> args = new List<string>
            {
                "-B", "-u", "-X", "utf8", QuoteArg(script),
                "--root", QuoteArg(layout.Root),
                spine ? "--spine" : "--painting", QuoteArg(source),
                "--output", QuoteArg(outDir)
            };
            if (!spine && opt.ExtractFaces) args.Add("--faces");
            if (!spine && layout.IsFile)
            {
                args.Add("--names");
                args.Add(QuoteArg(Path.GetFileName(layout.FilePath)));
            }
            if (!opt.Overwrite) args.Add("--skip-existing");

            int total = -1, done = 0, skipped = 0, failed = 0, faces = 0, faceFailures = 0;
            string firstError = null;
            Func<string, string> filter = delegate(string line)
            {
                string[] fields = line.Split('\t');
                if (fields[0] == "@@PAINT_PROGRESS@@" && fields.Length >= 4)
                {
                    if (status != null)
                        status(label + " " + fields[1] + "/" + fields[2] + "  " + AppUtil.Shorten(fields[3], 65));
                    return null;
                }
                if (fields[0] == "@@PAINT_ERROR@@" && fields.Length >= 3)
                {
                    string detail = fields[1] + "：" + fields[2];
                    if (firstError == null) firstError = detail;
                    return "[警告] " + label + " " + detail;
                }
                if (fields[0] == "@@PAINT_SUMMARY@@" && fields.Length >= 7)
                {
                    if (!int.TryParse(fields[1], out total) || !int.TryParse(fields[2], out done) ||
                        !int.TryParse(fields[3], out skipped) || !int.TryParse(fields[4], out failed) ||
                        !int.TryParse(fields[5], out faces) || !int.TryParse(fields[6], out faceFailures))
                    {
                        total = -1;
                        return "[错误] 无法读取导出统计。";
                    }
                    string summary = "[信息] " + label + " 处理 " + total + " 包，写入 " + done + "，已有 " + skipped + "，失败 " + failed;
                    if (!spine && opt.ExtractFaces)
                        summary += "，新增表情 " + faces + " 张，表情失败 " + faceFailures;
                    return summary;
                }
                return line;
            };

            ExtractionResult result = RunProcess(python, args, null, "PaintingRuntime", log, status, filter, true);
            if (!result.Success) return result;
            if (total < 0)
                result.Error = "导出工具未返回处理结果，请查看运行日志。";
            else if (total == 0)
                result.Error = spine ? "没有找到 Spine 资源包。" : "没有找到可重建的主立绘，请检查 painting 中的预制体及 _tex 依赖。";
            else if (done + skipped == 0)
                result.Error = firstError ?? "所有资源均导出失败，请查看运行日志。";
            else if (failed + faceFailures > 0)
                result.Warnings.Add(label + " 有 " + (failed + faceFailures) + " 项失败。" + firstError);
            return result;
        }

        private string ExtractArchive(string archivePath, string destDir, Action<string> log, Action<string> status)
        {
            try
            {
                using (FileStream fs = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    int total = zip.Entries.Count;
                    int index = 0;
                    string destRoot = Path.GetFullPath(destDir).TrimEnd('\\') + Path.DirectorySeparatorChar;
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (_cancelRequested) return null;
                        index++;
                        if (status != null && (index == 1 || index % 200 == 0 || index == total))
                            status("正在解压压缩包 " + index + "/" + total + "：" + AppUtil.Shorten(entry.FullName, 60));
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string rel = entry.FullName.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
                        string full;
                        try { full = Path.GetFullPath(Path.Combine(destDir, rel)); }
                        catch { continue; }
                        if (!full.StartsWith(destRoot, StringComparison.OrdinalIgnoreCase)) continue;
                        string dir = Path.GetDirectoryName(full);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        using (Stream es = entry.Open())
                        using (FileStream outFs = new FileStream(full, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            es.CopyTo(outFs);
                        }
                    }
                    if (log != null) log("[信息] 压缩包解压完成，共 " + index + " 项。");
                    return null;
                }
            }
            catch (InvalidDataException ex) { return "无法解压压缩包（不是有效的 APK / ZIP 文件？）：" + ex.Message; }
            catch (Exception ex) { return "解压压缩包失败：" + ex.Message; }
        }

        // Prefer a staging folder inside the output directory. %TEMP% can be
        // writable for an elevated shell but denied for the normal Explorer
        // process (sandboxed/restricted tokens), which broke selected-skin
        // extraction before the bundled CLI even started.
        private static string CreateWorkDirectory(string output, string prefix, Action<string> log)
        {
            string id = Guid.NewGuid().ToString("N");
            string[] candidates = new string[]
            {
                Path.Combine(output, ".azurlane-" + prefix + "-" + id),
                Path.Combine(Path.GetTempPath(), "AzurLaneL2DUnpacker", prefix + "_" + id),
                Path.Combine(AppPaths.BaseDir, "Temp", prefix + "_" + id)
            };
            Exception last = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    Directory.CreateDirectory(candidates[i]);
                    if (i > 0 && log != null) log("[提示] 首选临时目录不可用，临时工作目录改为：" + candidates[i]);
                    return candidates[i];
                }
                catch (Exception ex)
                {
                    last = ex;
                    try { if (Directory.Exists(candidates[i])) Directory.Delete(candidates[i], true); }
                    catch { }
                }
            }
            throw new IOException("无法创建临时工作目录（已尝试输出目录、系统临时目录和程序目录）。", last);
        }

        private static void TryDeleteDirectory(string dir, Action<string> log)
        {
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    if (Directory.Exists(dir))
                    {
                        foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                        {
                            try
                            {
                                FileAttributes attributes = File.GetAttributes(file);
                                if ((attributes & FileAttributes.ReadOnly) != 0)
                                    File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
                            }
                            catch { }
                        }
                        Directory.Delete(dir, true);
                    }
                    return;
                }
                catch { Thread.Sleep(300); }
            }
            if (log != null) log("[提示] 未能删除临时工作目录，可稍后手动删除：" + dir);
        }
    }
}
