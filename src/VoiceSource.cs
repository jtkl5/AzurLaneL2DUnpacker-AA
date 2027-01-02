using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace AzurLaneL2D
{
    internal static class VoiceSource
    {
        // Voice IDs, group indices and delays from AzurLaneTools/AzurLaneData CN:
        // ShareCfg/ship_skin_template.json and sharecfgdata/ship_skin_words.json.
        private sealed class Skin
        {
            public int Package { get; set; }
            public int Index { get; set; }
            public int SkinId { get; set; }
            public Dictionary<string, int> Delays { get; set; }
        }

        private static readonly object TableGate = new object();
        private static volatile Lazy<Dictionary<string, Skin>> Skins, ExtraSkins;
        private static volatile Lazy<Dictionary<string, Dictionary<string, object>>> Words, ExtraWords;
        private static volatile Lazy<Dictionary<string, Dictionary<string, string>>> OathLines;

        static VoiceSource() { ReloadTables(); }

        internal static void ReloadTables()
        {
            lock (TableGate)
            {
                Skins = new Lazy<Dictionary<string, Skin>>(ReadMap);
                Words = new Lazy<Dictionary<string, Dictionary<string, object>>>(ReadWords);
                ExtraSkins = new Lazy<Dictionary<string, Skin>>(() => Load<Skin>("voice-map-extra.json"));
                ExtraWords = new Lazy<Dictionary<string, Dictionary<string, object>>>(() => Load<Dictionary<string, object>>("voice-lines-extra.json"));
                OathLines = new Lazy<Dictionary<string, Dictionary<string, string>>>(() => Load<Dictionary<string, string>>("oath-lines.json"));
            }
        }

        private static Dictionary<string, T> Load<T>(string name)
        {
            string file = Path.Combine(AppPaths.BaseDir, "data", name);
            var result = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(file)) return result;
            try
            {
                var serializer = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
                var entries = serializer.Deserialize<Dictionary<string, T>>(File.ReadAllText(file));
                if (entries != null)
                    foreach (var entry in entries) result[entry.Key] = entry.Value;
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return result;
        }

        private static bool FindWords(int id, out Dictionary<string, object> row)
        {
            string key = id.ToString();
            return (Words.Value.TryGetValue(key, out row) || ExtraWords.Value.TryGetValue(key, out row)) && row != null;
        }

        private static Dictionary<string, Skin> ReadMap()
        {
            return Load<Skin>("voice-map.json");
        }

        // Read the constant tables in sharecfgdata/ship_skin_words without running game scripts.
        private sealed class WordReader
        {
            private readonly byte[] data;
            private int position, end;
            private static readonly System.Text.Encoding Utf8 = new System.Text.UTF8Encoding(false, true);

            public WordReader(string path)
            {
                if (new FileInfo(path).Length > 32 * 1024 * 1024) throw new InvalidDataException("字幕文件过大。");
                data = File.ReadAllBytes(path);
            }

            private uint Number()
            {
                uint value = 0;
                for (int shift = 0; shift <= 28 && position < end; shift += 7)
                {
                    byte part = data[position++];
                    if (shift == 28 && part > 15) break;
                    value |= (uint)(part & 127) << shift;
                    if (part < 128) return value;
                }
                throw new InvalidDataException("台词表中的数字格式异常。");
            }

            private string Value(uint tag)
            {
                if (tag < 3) return null;
                if (tag == 3) return Number().ToString();
                if (tag == 4) { Number(); Number(); return null; }
                uint length = tag - 5;
                if (length > end - position) throw new InvalidDataException("台词内容不完整。");
                int start = position;
                for (int i = 0; i < length; i++) data[position++] ^= unchecked((byte)(255 - i));
                return Utf8.GetString(data, start, (int)length);
            }

            public Dictionary<string, Dictionary<string, object>> Read()
            {
                var rows = new Dictionary<string, Dictionary<string, object>>();
                while (position < data.Length)
                {
                    end = data.Length;
                    uint size = Number();
                    if (size == 0 && position == end) break;
                    if (size < 7 || size > end - position) throw new InvalidDataException("无法识别游戏台词表。");
                    end = position + (int)size;
                    position += 4;
                    uint numbers = Number(), constants = Number(), instructions = Number();
                    if (instructions > (end - position) / 4 || constants > size || numbers > size)
                        throw new InvalidDataException("游戏台词表格式异常。");
                    position += (int)instructions * 4;
                    for (int n = 0; n < numbers; n++)
                        if ((Number() & 1) != 0) Number();
                    for (int i = 0; i < constants; i++)
                    {
                        uint tag = Number();
                        if (tag != 1) { Value(tag); continue; }
                        uint pairs = Number(), items = Number();
                        if (pairs > size || items > size) throw new InvalidDataException("台词记录过长。");
                        for (int j = 0; j < items; j++) Value(Number());
                        var row = new Dictionary<string, object>();
                        for (int j = 0; j < pairs; j++)
                        {
                            string key = Value(Number());
                            string value = Value(Number());
                            if (key != null && !string.IsNullOrWhiteSpace(value)) row[key] = value;
                        }
                        object id;
                        if (row.TryGetValue("id", out id) && (row.ContainsKey("login") || row.ContainsKey("main") ||
                            row.ContainsKey("touch") || row.ContainsKey("unlock")))
                            rows[(string)id] = row;
                    }
                    position = end;
                }
                if (rows.Count == 0) throw new InvalidDataException("没有读到可用的中文台词。");
                return rows;
            }
        }

        private static Dictionary<string, Dictionary<string, object>> ReadWords()
        {
            var table = Load<Dictionary<string, object>>("ship_skin_words.json");
            if (table.Count > 0) return table;
            string path = Path.Combine(AppPaths.BaseDir, "data", "ship_skin_words");
            if (File.Exists(path))
            {
                try { return new WordReader(path).Read(); }
                catch (InvalidDataException) { }
                catch (IOException) { }
                catch (ArgumentException) { }
                catch (UnauthorizedAccessException) { }
            }
            return table;
        }

        public static int ImportWords(string source)
        {
            string path = Path.Combine(AppPaths.BaseDir, "data", "ship_skin_words.json");
            if (new FileInfo(source).Length > 32 * 1024 * 1024) throw new InvalidDataException("字幕文件过大。");
            var serializer = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            Dictionary<string, Dictionary<string, object>> entries;
            if (source.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                entries = serializer.Deserialize<Dictionary<string, Dictionary<string, object>>>(File.ReadAllText(source));
            else entries = new WordReader(source).Read();
            if (entries == null || !System.Linq.Enumerable.Any(entries.Values, item => item != null && item.ContainsKey("login")))
                throw new InvalidDataException("请选择 ship_skin_words 或 ship_skin_words.json 台词表。");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, serializer.Serialize(entries));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                lock (TableGate)
                    Words = new Lazy<Dictionary<string, Dictionary<string, object>>>(() => entries);
                return entries.Count;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static int RefreshWords(string modelPath)
        {
            const string name = "ship_skin_words";
            foreach (string folder in LocalFolders(modelPath))
            {
                var root = new DirectoryInfo(folder);
                if (root.Name.Equals("cue", StringComparison.OrdinalIgnoreCase) && root.Parent != null)
                    root = root.Parent;
                string path = Path.Combine(root.FullName, "sharecfgdata", name);
                if (File.Exists(path)) return ImportWords(path);
            }
            var notes = new List<string>();
            var file = new BundleFile { Category = "sharecfgdata", Name = name };
            foreach (var source in AndroidBridge.Find(CancellationToken.None, notes))
            {
                string temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".words");
                try
                {
                    AndroidBridge.Pull(source, file, temp, CancellationToken.None);
                    return ImportWords(temp);
                }
                catch (IOException ex) { notes.Add(ex.Message); }
                catch (TimeoutException ex) { notes.Add(ex.Message); }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            throw new FileNotFoundException("未找到游戏台词表，请启动模拟器或手动导入。");
        }

        private static Skin Lookup(string path)
        {
            string name = Regex.Replace(Path.GetFileName(path), @"(?i)(?:\.model3\.json|\.skel(?:\.dat)?|\.png|\.json)$", "");
            if (AppUtil.IsAsmr(name)) return null;
            Skin skin;
            if (Skins.Value.TryGetValue(name, out skin)) return skin;
            if (path.EndsWith(".model3.json",StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            {
                try { name=LiveCatalog.ModelKey(path,CubismModel.Json(path)); }
                catch (IOException) { }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                if (Skins.Value.TryGetValue(name,out skin)) return skin;
            }
            var entry=LiveCatalog.Get(name);
            if (entry!=null && entry.Package>0)
                return new Skin { Package=entry.Package, Index=entry.Index, SkinId=entry.SkinId, Delays=entry.Delays };
            if (ExtraSkins.Value.TryGetValue(name, out skin)) return skin;
            // Resolve the costume before guessing an index for a layered Spine export.
            if (!path.EndsWith(".model3.json", StringComparison.OrdinalIgnoreCase))
            {
                string layer = Regex.Replace(name, @"(?i)[bmt]\d*$", "");
                if (layer != name && (Skins.Value.TryGetValue(layer, out skin) ||
                    ExtraSkins.Value.TryGetValue(layer, out skin))) return skin;
                if (Regex.IsMatch(layer, @"(?i)_(?:\d+|hx|n|rw)$")) name = layer;
            }
            name = Regex.Replace(name, @"(?i)(?:_(?:hx|n|rw))+$", "");
            if (Skins.Value.TryGetValue(name, out skin) || ExtraSkins.Value.TryGetValue(name, out skin)) return skin;

            // Newer costumes usually follow the base_2 -> _1, base_3 -> _2 convention.
            var match = Regex.Match(name, @"^(.+)_(\d{1,2})$");
            if (!match.Success || !Skins.Value.TryGetValue(match.Groups[1].Value, out skin)) return null;
            int index = int.Parse(match.Groups[2].Value) - 1;
            if (index < 1 || skin == null || skin.Index != 0) return null;
            return new Skin { Package = skin.Package, Index = index, SkinId = skin.Package * 10 + index };
        }

        private static readonly string OathFile = Path.Combine(AppPaths.BaseDir, "preview-oaths.txt");

        private static string OathKey(string modelPath)
        {
            Skin skin = Lookup(modelPath);
            return skin != null && skin.Package > 0 ? "cv-" + skin.Package : "model-" + Path.GetFileName(modelPath);
        }

        private static HashSet<string> Oaths()
        {
            return new HashSet<string>(File.Exists(OathFile) ? File.ReadAllLines(OathFile) : new string[0],
                StringComparer.OrdinalIgnoreCase);
        }

        internal static bool IsOathed(string modelPath)
        {
            return Oaths().Contains(OathKey(modelPath));
        }

        internal static void SaveOath(string modelPath, bool enabled)
        {
            string key = OathKey(modelPath);
            using (var gate = new Mutex(false, @"Local\AzurLaneL2DUnpacker.Oaths"))
            {
                try { if (!gate.WaitOne(1500)) throw new IOException("誓约设置正忙。"); }
                catch (AbandonedMutexException) { }
                try
                {
                    var keys = Oaths();
                    if (enabled ? !keys.Add(key) : !keys.Remove(key)) return;
                    string temp = OathFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllLines(temp, keys);
                        if (File.Exists(OathFile)) File.Replace(temp, OathFile, null);
                        else File.Move(temp, OathFile);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
                finally { gate.ReleaseMutex(); }
            }
        }

        private static int MainCount(int id)
        {
            Dictionary<string, object> row;
            object lines;
            if (!FindWords(id, out row) ||
                !row.TryGetValue("main", out lines) || string.IsNullOrWhiteSpace(lines as string)) return 0;
            return ((string)lines).Split('|').Length;
        }

        internal static int BaseMainCount(string modelPath)
        {
            var skin = Lookup(modelPath);
            return skin == null ? 0 : MainCount(skin.Package * 10);
        }

        private const string CuePattern = @"^(main_\d+|touch_[12]|touch_head|feeling[1-5]|[a-z_]+?)(?:_(\d{1,2}))?$";

        private static string OathSubtitle(Skin skin, string stem)
        {
            var match = Regex.Match(stem, CuePattern);
            if (!match.Success) return null;
            int id = skin.Package * 10;
            if (match.Groups[2].Success)
            {
                if (int.Parse(match.Groups[2].Value) != skin.Index) return null;
                id = skin.SkinId;
            }
            Dictionary<string, string> row;
            if (!OathLines.Value.TryGetValue(id.ToString(), out row) || row == null) return null;
            string field = Field(match.Groups[1].Value), line;
            int part;
            if (field.StartsWith("main_", StringComparison.Ordinal) && int.TryParse(field.Substring(5), out part))
            {
                int count = MainCount(id);
                if (part > count && count > 0) { field = "main_extra"; part -= count; }
                else field = "main";
                if (!row.TryGetValue(field, out line) || line == null) return null;
                var lines = line.Split('|');
                if (part < 1 || part > lines.Length) return null;
                line = lines[part - 1];
            }
            else if (!row.TryGetValue(field, out line)) return null;
            return string.IsNullOrWhiteSpace(line) || line.Trim() == "nil" ? null : line.Trim();
        }

        public static string Suffix(string modelPath)
        {
            var skin = Lookup(modelPath);
            return skin == null || skin.Index <= 0 ? "" : "_" + skin.Index;
        }

        internal static string Field(string action)
        {
            switch (action)
            {
                case "get": return "unlock";
                case "task": return "mission";
                case "present_like": return "gift_prefer";
                case "present_dislike": return "gift_dislike";
                case "touch_body":
                case "touch_1": return "touch";
                case "touch_special":
                case "touch_2": return "touch2";
                case "touch_head": return "headtouch";
                case "wedding": return "propose";
                case "complete": return "expedition";
                default: return action;
            }
        }

        public static int DelayMs(string modelPath, string action)
        {
            var skin = Lookup(modelPath);
            int value;
            if (skin != null && skin.Delays != null && !string.IsNullOrEmpty(action) &&
                skin.Delays.TryGetValue(Field(action), out value)) return value;
            return 0;
        }

        internal static bool IsVoiceEntry(string cue, string line)
        {
            return !Regex.IsMatch(cue, @"^(?:id(?:_|$)|\d+$)", RegexOptions.IgnoreCase) &&
                (string.IsNullOrWhiteSpace(line) || !line.Trim().All(char.IsDigit));
        }

        internal static string VoiceTitle(string cue)
        {
            string stem = Regex.Replace(cue.ToLowerInvariant(), "_ex1100$", "");
            var match = Regex.Match(stem, CuePattern);
            string field = Field(match.Success ? match.Groups[1].Value : stem);
            if (field.StartsWith("main_", StringComparison.Ordinal)) return "主界面 " + field.Substring(5);
            switch (field)
            {
                case "headtouch": return "摸头";
                case "touch2": return "特殊触摸";
                case "touch": return "普通触摸";
                case "home": return "回港";
                case "unlock": return "获得";
                case "login": return "登录";
                case "detail": return "查看详情";
                case "profile": return "自我介绍";
                case "mission": return "任务提醒";
                case "mission_complete": return "任务完成";
                case "mail": return "邮件提醒";
                case "expedition": return "委托完成";
                case "upgrade": return "强化成功";
                case "battle": return "战斗开始";
                case "win_mvp": return "胜利";
                case "lose": return "失败";
                case "skill": return "技能";
                case "hp_warning": return "血量告急";
                case "feeling1": return "失望";
                case "feeling2": return "陌生";
                case "feeling3": return "友好";
                case "feeling4": return "喜欢";
                case "feeling5": return "爱";
                case "propose": return "誓约";
                case "gift_prefer": return "喜欢的礼物";
                case "gift_dislike": return "不喜欢的礼物";
                case "vote": return "投票";
                default: return cue;
            }
        }

        internal static IEnumerable<string> PaintingCues(string path)
        {
            var skin = Lookup(path);
            Dictionary<string, object> row;
            if (skin == null) yield break;
            foreach (int id in new[] { skin.SkinId, skin.Package * 10 }.Distinct())
            {
            if (!FindWords(id, out row)) continue;
            foreach (var pair in row)
            {
                if (string.IsNullOrWhiteSpace(pair.Value as string) || !IsVoiceEntry(pair.Key, pair.Value as string) ||
                    pair.Key == "name" || pair.Key == "painting" ||
                    pair.Key == "drop_descrip" || pair.Key.StartsWith("voice_key")) continue;
                if (pair.Key == "main")
                {
                    for (int i=1; i<=MainCount(id); i++) yield return "main_" + i;
                }
                else yield return VoiceLibrary.CueName(pair.Key);
            }
            }
        }

        public static string Subtitle(string modelPath, string cue)
        {
            if (string.IsNullOrEmpty(cue)) return null;
            var skin = Lookup(modelPath);
            if (skin == null) return null;
            string key = Path.GetFileNameWithoutExtension(cue).ToLowerInvariant();
            if (key.EndsWith("_ex1100", StringComparison.Ordinal))
                return OathSubtitle(skin, key.Substring(0, key.Length - "_ex1100".Length));

            var match = Regex.Match(key, CuePattern);
            if (!match.Success) return null;
            int index = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 0;
            int id = skin.SkinId;
            if (index != skin.Index)
            {
                // Some alternate costumes have a separate range of IDs. Use the
                // actual speaker and variant to locate a fallback subtitle.
                id = 0;
                foreach (var item in Skins.Value.Values)
                {
                    if (item == null || item.Package != skin.Package || item.Index != index) continue;
                    id = item.SkinId;
                    break;
                }
            }
            if (id == 0 && index <= 9) id = skin.Package * 10 + index;
            if (id == 0) return null;
            Dictionary<string, object> words;
            if (!FindWords(id, out words)) return null;
            string field = Field(match.Groups[1].Value);
            bool main = field.StartsWith("main_", StringComparison.Ordinal);
            object value;
            if (!words.TryGetValue(main ? "main" : field, out value)) return null;
            string line = value as string;
            if (string.IsNullOrEmpty(line)) return null;
            if (main)
            {
                int part;
                string[] lines = line.Split('|');
                if (!int.TryParse(field.Substring(5), out part) || part < 1 || part > lines.Length) return null;
                line = lines[part - 1];
            }
            return string.IsNullOrWhiteSpace(line) ? null : line.Trim();
        }

        private static IEnumerable<string> LocalFolders(string modelPath)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(modelPath));
            yield return folder;
            yield return Path.Combine(folder, "cue");
            yield return Path.Combine(AppPaths.BaseDir, "cue");
            string input = AppPaths.ResolvePath(AppConfig.Load().LastInput);
            if (File.Exists(input)) input = Path.GetDirectoryName(input);
            if (!Directory.Exists(input)) yield break;
            var dir = new DirectoryInfo(input);
            yield return dir.FullName;
            yield return Path.Combine(dir.FullName, "cue");
            yield return Path.Combine(dir.FullName, "AssetBundles", "cue");
            if (dir.Parent != null) yield return Path.Combine(dir.Parent.FullName, "cue");
        }

        private static bool IsPackage(string path)
        {
            if (!File.Exists(path)) return false;
            using (var file = File.OpenRead(path))
            {
                // Big-endian UTF table length excludes the first eight bytes.
                if (file.Length < 32 || file.ReadByte() != '@' || file.ReadByte() != 'U' ||
                    file.ReadByte() != 'T' || file.ReadByte() != 'F') return false;
                long length = 0;
                for (int i = 0; i < 4; i++) length = (length << 8) + file.ReadByte();
                return length >= 24 && length + 8 <= file.Length;
            }
        }

        public static string FindPackage(string modelPath, string cacheFolder, out string suffix)
        {
            var skin = Lookup(modelPath);
            suffix = Suffix(modelPath);
            if (skin == null || skin.Package < 1)
                throw new FileNotFoundException("没有匹配到当前皮肤的角色编号，请手动选择语音包。");
            var file = new BundleFile { Category = "cue", Name = "cv-" + skin.Package + ".b" };
            foreach (string folder in LocalFolders(modelPath))
            {
                string local = Path.Combine(folder, file.Name);
                if (IsPackage(local)) return local;
            }
            string cached = Path.Combine(cacheFolder, file.Name);
            if (IsPackage(cached)) return cached;
            Directory.CreateDirectory(cacheFolder);
            var notes = new List<string>();
            foreach (var source in AndroidBridge.Find(CancellationToken.None, notes))
            {
                string temp = cached + "." + Guid.NewGuid().ToString("N") + ".part";
                try
                {
                    AndroidBridge.Pull(source, file, temp, CancellationToken.None);
                    if (!IsPackage(temp)) throw new InvalidDataException("语音包文件不完整，请在游戏中重新下载。");
                    if (IsPackage(cached)) return cached;
                    if (File.Exists(cached)) File.Replace(temp, cached, null);
                    else File.Move(temp, cached);
                    return cached;
                }
                catch (IOException ex)
                {
                    if (IsPackage(cached)) return cached;
                    notes.Add(ex.Message);
                }
                catch (TimeoutException ex) { notes.Add(ex.Message); }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            string detail = notes.Count == 0 ? "" : Environment.NewLine + notes[0];
            throw new FileNotFoundException("找不到 " + file.Name +
                "。请启动模拟器并在游戏中下载角色语音，或将该文件放在模型目录中。" + detail);
        }
    }
}
