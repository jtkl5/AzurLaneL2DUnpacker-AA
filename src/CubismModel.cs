using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AzurLaneL2D
{
    internal static class CubismRuntime
    {
        private const string Library = "Live2DCubismCore.dll";

        internal static bool EnsureExtracted()
        {
            string target = Path.Combine(AppPaths.PreviewRuntimeDir, Library);
            if (File.Exists(target)) return true;

            string preferred = Path.Combine(AppPaths.PreviewRuntimeDir, "Live2DCubismCore.zip");
            if (File.Exists(preferred) && TryArchive(preferred, target)) return true;
            foreach (string folder in new[] { AppPaths.PreviewRuntimeDir, AppPaths.BaseDir })
            {
                string[] paths;
                try { paths = Directory.GetFiles(folder, "*.zip"); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                Array.Sort(paths, StringComparer.OrdinalIgnoreCase);
                foreach (string path in paths)
                {
                    if (!path.Equals(preferred, StringComparison.OrdinalIgnoreCase) &&
                        Path.GetFileName(path).IndexOf("Cubism", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        TryArchive(path, target)) return true;
                }
            }
            return File.Exists(target);
        }

        private static int Rank(string name)
        {
            string path = "/" + name.Replace('\\', '/').ToLowerInvariant();
            if (!path.EndsWith("/" + Library, StringComparison.OrdinalIgnoreCase) ||
                path.Contains("/x86/") || path.Contains("/win32/") || path.Contains("/macos/") ||
                path.Contains("/linux/") || path.Contains("/android/") || path.Contains("/ios/")) return -1;
            if (path.Contains("/x86_64/") || path.Contains("/x64/") || path.Contains("/win64/"))
                return path.Contains("/windows/") ? 3 : 2;
            return path.Length == Library.Length + 1 ? 1 : 0;
        }

        private static bool IsWindowsX64Dll(byte[] bytes)
        {
            if (bytes.Length < 0x100 || bytes[0] != 'M' || bytes[1] != 'Z') return false;
            int pe = BitConverter.ToInt32(bytes, 0x3c);
            return pe >= 0x40 && pe <= bytes.Length - 26 &&
                BitConverter.ToUInt32(bytes, pe) == 0x00004550 &&
                BitConverter.ToUInt16(bytes, pe + 4) == 0x8664 &&
                (BitConverter.ToUInt16(bytes, pe + 22) & 0x2000) != 0 && // IMAGE_FILE_DLL
                BitConverter.ToUInt16(bytes, pe + 24) == 0x20b;          // PE32+
        }

        private static bool TryArchive(string path, string target)
        {
            try
            {
                using (ZipArchive zip = ZipFile.OpenRead(path))
                {
                    var candidates = from entry in zip.Entries
                                     let rank = Rank(entry.FullName)
                                     where rank >= 0
                                     orderby rank descending
                                     select entry;
                    foreach (ZipArchiveEntry entry in candidates)
                    {
                        // Bound decompression even if an archive lies about its uncompressed size.
                        if (entry.Length < 0x100 || entry.Length > 32 * 1024 * 1024) continue;
                        byte[] bytes;
                        try
                        {
                            using (BinaryReader reader = new BinaryReader(entry.Open()))
                            {
                                bytes = reader.ReadBytes((int)entry.Length);
                                if (bytes.Length != entry.Length || reader.BaseStream.ReadByte() != -1) continue;
                            }
                        }
                        catch (InvalidDataException) { continue; }
                        if (!IsWindowsX64Dll(bytes)) continue;
                        return Install(bytes, target);
                    }
                }
            }
            // A broken or locked optional archive must not prevent startup or later candidates.
            catch (Exception) { return File.Exists(target); }
            return false;
        }

        private static bool Install(byte[] bytes, string target)
        {
            string folder = Path.GetDirectoryName(target);
            Directory.CreateDirectory(folder);
            string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, target);
                return true;
            }
            catch (IOException)
            {
                // A concurrent launch can publish its complete copy first.
                return File.Exists(target);
            }
            finally { File.Delete(temp); }
        }
    }

    internal sealed class CubismModel : PreviewModel
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll")]
        private static extern bool FreeLibrary(IntPtr module);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr Revive(IntPtr data, int length);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr Initialize(IntPtr moc, IntPtr data, int length);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Count(IntPtr model);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr Access(IntPtr model);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void Update(IntPtr model);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void CanvasInfo(IntPtr model, out PointF size, out PointF origin, out float ppu);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CheckMoc(IntPtr data, int length);

        private IntPtr dll, mocBuffer, modelBuffer, model, parameters, parts, orders, opacities;
        private IntPtr dynamicFlags, multiplyColors;
        private Update update, resetFlags;
        private float[] initial, initialParts;
        private readonly Dictionary<string, int> parameterIds = new Dictionary<string, int>();
        private readonly Dictionary<string, int> partIds = new Dictionary<string, int>();
        public string DirectoryPath { get; private set; }
        public string Key { get; private set; }
        internal LiveSkinSnapshot Snapshot { get; private set; }
        internal LiveEntry RuleEntry { get; private set; }
        internal L2dRuleEngine Engine { get; private set; }
        internal bool IsLegacy { get { return Snapshot.Source == "legacy"; } }

        internal int ParameterIndex(string id)
        {
            int index;
            return !string.IsNullOrEmpty(id) && parameterIds.TryGetValue(id, out index) ? index : -1;
        }

        internal float Initial(int index) { return initial[index]; }
        public int LinkedFiles { get; private set; }
        private readonly List<string> companions = new List<string>();

        private void IndexFiles(string folder, int depth)
        {
            foreach (var file in new DirectoryInfo(folder).GetFiles())
                if ((file.Attributes & FileAttributes.ReparsePoint)==0) companions.Add(file.FullName);
            if (depth == 0) return;
            foreach (var dir in new DirectoryInfo(folder).GetDirectories())
            {
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    dir.Name.Equals("VoiceCache",StringComparison.OrdinalIgnoreCase)) continue;
                if (dir.GetFiles("*.model3.json").Length != 0) continue;
                IndexFiles(dir.FullName, depth-1);
            }
        }

        private string Companion(Dictionary<string,object> refs, string field, string suffix)
        {
            object raw;
            string rel = refs.TryGetValue(field,out raw) ? raw as string : null;
            if (!string.IsNullOrWhiteSpace(rel) && File.Exists(Resolve(rel))) return rel;
            string match = UniqueFile(Path.GetFileName(rel)) ?? UniqueFile(Key + suffix);
            if (match == null && companions.FindAll(p=>p.EndsWith(".moc3",StringComparison.OrdinalIgnoreCase)).Count==1)
            {
                var candidates = companions.FindAll(p=>p.EndsWith(suffix,StringComparison.OrdinalIgnoreCase));
                if (candidates.Count==1) match=candidates[0];
            }
            if (match!=null) LinkedFiles++;
            return match;
        }

        private string UniqueFile(string name)
        {
            var matches=companions.FindAll(p=>string.Equals(Path.GetFileName(p),name,StringComparison.OrdinalIgnoreCase));
            return matches.Count==1 ? matches[0] : null;
        }
        private Motion motion;

        private T Bind<T>(string name) where T : class
        {
            IntPtr proc = GetProcAddress(dll, "csm" + name);
            if (proc == IntPtr.Zero) throw new InvalidDataException("内置 Cubism Core 缺少 " + name + "，请恢复完整的预览组件。");
            return (T)(object)Marshal.GetDelegateForFunctionPointer(proc, typeof(T));
        }

        private IntPtr Data(string field)
        {
            return Bind<Access>("Get" + field)(model);
        }

        private static IntPtr Allocate(int length, out IntPtr buffer)
        {
            if (length <= 0) throw new InvalidDataException("无效的模型数据长度。");
            buffer = Marshal.AllocHGlobal(checked(length + 63));
            return new IntPtr((buffer.ToInt64() + 63) & ~63L);
        }

        private static IntPtr At(IntPtr pointers, int index)
        {
            return Marshal.ReadIntPtr(pointers, index * IntPtr.Size);
        }

        private float[] ReadIds(string kind, IntPtr values, Dictionary<string, int> ids)
        {
            int count = Bind<Count>("Get" + kind + "Count")(model);
            IntPtr keys = Data(kind + "Ids");
            for (int i = 0; i < count; i++)
                ids[Marshal.PtrToStringAnsi(At(keys, i))] = i;
            var defaults = new float[count];
            if (count > 0) Marshal.Copy(values, defaults, 0, count);
            return defaults;
        }

        public string[] DrawableIds;
        private readonly Dictionary<string,int> drawableIndices =
            new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);

        private void ReadMeshes()
        {
            int count = Bind<Count>("GetDrawableCount")(model);
            if (count <= 0) throw new InvalidDataException("模型没有可绘制的图层。");
            DrawableIds = new string[count];
            IntPtr drawIds = Data("DrawableIds");
            Meshes = new Mesh[count];
            Order = new int[count];
            orders = Data("DrawableRenderOrders");
            opacities = Data("DrawableOpacities");
            IntPtr textures = Data("DrawableTextureIndices");
            dynamicFlags = Data("DrawableDynamicFlags");
            multiplyColors = GetProcAddress(dll, "csmGetDrawableMultiplyColors") == IntPtr.Zero ?
                IntPtr.Zero : Data("DrawableMultiplyColors");
            IntPtr flags = Data("DrawableConstantFlags");
            IntPtr vertexCounts = Data("DrawableVertexCounts");
            IntPtr positions = Data("DrawableVertexPositions");
            IntPtr coords = Data("DrawableVertexUvs");
            IntPtr maskCounts = Data("DrawableMaskCounts");
            IntPtr masks = Data("DrawableMasks");
            IntPtr indexCounts = Data("DrawableIndexCounts");
            IntPtr indices = Data("DrawableIndices");
            for (int i = 0; i < count; i++)
            {
                DrawableIds[i] = Marshal.PtrToStringAnsi(At(drawIds, i));
                if (!string.IsNullOrEmpty(DrawableIds[i]) && !drawableIndices.ContainsKey(DrawableIds[i]))
                    drawableIndices.Add(DrawableIds[i], i);
                var mesh = new Mesh();
                mesh.TextureIndex = Marshal.ReadInt32(textures, i * 4);
                mesh.Flags = Marshal.ReadByte(flags, i);
                mesh.Positions = At(positions, i);
                mesh.Points = new float[checked(2 * Marshal.ReadInt32(vertexCounts, i * 4))];
                mesh.UV = new float[mesh.Points.Length];
                mesh.Indices = new short[Marshal.ReadInt32(indexCounts, i * 4)];
                mesh.Masks = new int[Marshal.ReadInt32(maskCounts, i * 4)];
                if (mesh.UV.Length > 0) Marshal.Copy(At(coords, i), mesh.UV, 0, mesh.UV.Length);
                if (mesh.Indices.Length > 0) Marshal.Copy(At(indices, i), mesh.Indices, 0, mesh.Indices.Length);
                if (mesh.Masks.Length > 0) Marshal.Copy(At(masks, i), mesh.Masks, 0, mesh.Masks.Length);
                if (mesh.TextureIndex < 0 || mesh.TextureIndex >= Textures.Length)
                    throw new InvalidDataException("缺少模型引用的贴图 " + mesh.TextureIndex);
                for (int k = 1; k < mesh.UV.Length; k += 2) mesh.UV[k] = 1 - mesh.UV[k];
                Meshes[i] = mesh;
            }
        }

        internal static Dictionary<string, object> Json(string file)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            return serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
        }

        private string Resolve(string relative)
        {
            if (string.IsNullOrWhiteSpace(relative)) throw new InvalidDataException("模型引用的文件名为空。");
            string path = Path.GetFullPath(Path.Combine(DirectoryPath, relative));
            if (!AppUtil.IsSameOrInside(path, DirectoryPath)) throw new InvalidDataException("模型文件引用超出当前目录。");
            return path;
        }

        public readonly List<string> MissingMotions = new List<string>();

        private void ReadClips(Dictionary<string, object> refs)
        {
            object value;
            refs.TryGetValue("Motions", out value);
            var groups = value as Dictionary<string, object> ?? new Dictionary<string, object>();
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = companions.FindAll(p=>p.EndsWith(".motion3.json",StringComparison.OrdinalIgnoreCase));
            files.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (var group in groups)
            {
                var entries = group.Value as IList;
                if (entries == null) continue;
                foreach (object entry in entries)
                {
                    var file = entry as Dictionary<string, object>;
                    if (file == null || !file.ContainsKey("File")) continue;
                    var relative = file["File"] as string;
                    if (string.IsNullOrWhiteSpace(relative)) continue;
                    string path = Resolve(relative);
                    string label = group.Key;
                    if (entries.Count > 1 || string.IsNullOrEmpty(label))
                        label = Regex.Replace(Path.GetFileName(path),@"\.motion3\.json$","",RegexOptions.IgnoreCase);
                    if (!File.Exists(path))
                    {
                        string name = Path.GetFileName(path);
                        path = UniqueFile(name) ?? UniqueFile(label + ".motion3.json");
                        if (path == null) { MissingMotions.Add(name); continue; }
                        LinkedFiles++;
                    }
                    if (!found.Add(path) && Clips.Exists(c=>string.Equals(c.Label,label,StringComparison.OrdinalIgnoreCase))) continue;
                    float? fade = Motion.Fade(file, "FadeInTime");
                    if (fade.HasValue) registrations[label] = fade.Value;
                    Clips.Add(new Clip { Label = label, Path = path });
                }
            }
            bool shared=companions.FindAll(p=>p.EndsWith(".model3.json",StringComparison.OrdinalIgnoreCase)).Count>1;
            foreach (string path in files)
            {
                if (shared) break;
                if (!found.Add(path)) continue;
                string name = Path.GetFileName(path);
                string label = name.Substring(0, name.Length - ".motion3.json".Length);
                if (UniqueFile(name)!=null && !Clips.Exists(item => string.Equals(item.Label, label, StringComparison.OrdinalIgnoreCase)))
                {
                    Clips.Add(new Clip { Label = label, Path = path });
                    LinkedFiles++;
                }
            }
            int idle = Clips.FindIndex(clip => string.Equals(clip.Label, "idle", StringComparison.OrdinalIgnoreCase));
            if (idle < 0) idle = Clips.FindIndex(clip => clip.Label.StartsWith("idle", StringComparison.OrdinalIgnoreCase));
            if (idle > 0)
            {
                Clip first = Clips[idle];
                Clips.RemoveAt(idle);
                Clips.Insert(0, first);
            }
        }

        public CubismModel(string modelPath)
        {
            try
            {
                if (!Environment.Is64BitProcess) throw new InvalidOperationException("预览需要 64 位 Windows。");
                if (!modelPath.EndsWith(".model3.json", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("窗口预览支持 .model3.json 和配套的 .moc3 文件。");
                DirectoryPath = Path.GetDirectoryName(Path.GetFullPath(modelPath));
                var doc = Json(modelPath);
                Key = LiveCatalog.ModelKey(modelPath,doc);
                IndexFiles(DirectoryPath,4);
                object raw;
                var refs = doc.TryGetValue("FileReferences",out raw) ? raw as Dictionary<string,object> : null;
                if (refs==null) refs = new Dictionary<string,object>();
                string mocFile = Companion(refs,"Moc",".moc3");
                if (mocFile==null) throw new InvalidDataException("找不到唯一匹配的 .moc3 模型文件，请检查解包目录。");
                byte[] bytes = File.ReadAllBytes(Resolve(mocFile));
                if (bytes.Length < 64 || BitConverter.ToUInt32(bytes, 0) != 0x33434f4d)
                    throw new InvalidDataException("模型文件缺少有效的 MOC3 数据。");
                CubismRuntime.EnsureExtracted();
                dll = LoadLibraryEx(AppPaths.PreviewLibrary("Live2DCubismCore.dll"), IntPtr.Zero, 0x900);
                if (dll == IntPtr.Zero) throw new InvalidOperationException("无法加载内置 Cubism Core，请检查预览组件是否完整。系统错误码 " + Marshal.GetLastWin32Error() + "。");
                IntPtr data = Allocate(bytes.Length, out mocBuffer);
                Marshal.Copy(bytes, 0, data, bytes.Length);
                if (GetProcAddress(dll, "csmHasMocConsistency") != IntPtr.Zero &&
                    Bind<CheckMoc>("HasMocConsistency")(data, bytes.Length) == 0)
                    throw new InvalidDataException("MOC3 文件校验失败，请检查模型文件是否完整。");
                IntPtr moc = Bind<Revive>("ReviveMocInPlace")(data, bytes.Length);
                if (moc == IntPtr.Zero) throw new InvalidDataException("当前 Cubism Core 无法读取此模型。");
                int length = Bind<Count>("GetSizeofModel")(moc);
                model = Bind<Initialize>("InitializeModelInPlace")(moc, Allocate(length, out modelBuffer), length);
                if (model == IntPtr.Zero) throw new InvalidDataException("Live2D 模型初始化失败。");
                update = Bind<Update>("UpdateModel");
                resetFlags = Bind<Update>("ResetDrawableDynamicFlags");
                Bind<CanvasInfo>("ReadCanvasInfo")(model, out Size, out Origin, out Scale);
                if (!(Size.X > 0 && Size.Y > 0 && Scale > 0)) throw new InvalidDataException("模型画布无效。");
                parameters = Data("ParameterValues");
                parts = Data("PartOpacities");
                initial = ReadIds("Parameter", parameters, parameterIds);
                initialParts = ReadIds("Part", parts, partIds);
                InitMotion();
                var textures = refs.TryGetValue("Textures",out raw) ? raw as IList : null;
                if (textures==null || textures.Count==0)
                {
                    var pages = companions.FindAll(p=>Regex.IsMatch(Path.GetFileName(p),@"^texture_?\d+\.png$",RegexOptions.IgnoreCase));
                    if (pages.Count==0 || companions.FindAll(p=>p.EndsWith(".moc3",StringComparison.OrdinalIgnoreCase)).Count!=1)
                        throw new InvalidDataException("缺少贴图配置，请重新解包。");
                    var ordered = new string[pages.Count];
                    foreach (var page in pages)
                    {
                        int n;
                        if (!int.TryParse(Regex.Match(Path.GetFileName(page),@"\d+").Value,out n) || n>=ordered.Length || ordered[n]!=null)
                            throw new InvalidDataException("贴图序号不连续或重名，无法自动关联。");
                        ordered[n]=page;
                    }
                    textures=ordered;
                    LinkedFiles+=ordered.Length;
                }
                Textures = new Texture[textures.Count];
                for (int i = 0; i < textures.Count; i++)
                {
                    string path=Resolve((string)textures[i]);
                    if (!File.Exists(path))
                    {
                        string page=UniqueFile(Path.GetFileName(path));
                        if (page==null) throw new InvalidDataException("未找到唯一匹配的贴图 " + Path.GetFileName(path));
                        path=page;
                        LinkedFiles++;
                    }
                    Textures[i] = new Texture(path);
                }
                ReadClips(refs);
                var effect = Clips.Find(c => string.Equals(c.Label, "effect", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Path.GetFileName(c.Path), "effect.motion3.json", StringComparison.OrdinalIgnoreCase));
                if (effect != null)
                {
                    try { effectMotion = LoadMotion(effect.Path); }
                    catch (Exception) { MissingMotions.Add(effect.Label); }
                }
                ReadExpressions(refs);
                ReadMeshes();
                ReadSceneControls();
                ReadTouchParameters();
                string displayInfo=Companion(refs,"DisplayInfo",".cdi3.json");
                if (displayInfo!=null) ReadNamedSwitches(displayInfo);
                string physics=Companion(refs,"Physics",".physics3.json");
                if (physics!=null) ReadSwitchOutputs(Resolve(physics));
                Snapshot = LiveCatalog.ResolveForSkin(this);
                RuleEntry = IsLegacy ? LiveCatalog.Get(Key) : Snapshot.Copy();
                if (RuleEntry != null && RuleEntry.Rules != null)
                    foreach (var rule in RuleEntry.Rules)
                        if (rule != null && (rule.Revert == -1 || rule.Keep || rule.Toggle.HasValue))
                        {
                            int main = ParameterIndex(rule.Parameter), horizontal = ParameterIndex(rule.Horizontal);
                            if (main >= 0) persistentChannels.Add(main);
                            if (horizontal >= 0) persistentChannels.Add(horizontal);
                        }
                Engine = new L2dRuleEngine(this, Snapshot);
            }
            catch { Dispose(); throw; }
        }

        private readonly Dictionary<string, int> parameterClips = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,string> expressions = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private sealed class ExpressionValue { public int Index; public string Blend; public float Value; }
        private readonly List<ExpressionValue> expression = new List<ExpressionValue>();

        private void ReadExpressions(Dictionary<string,object> refs)
        {
            object rows;
            if (refs.TryGetValue("Expressions",out rows) && rows is IList)
                foreach (var raw in (IList)rows)
                {
                    var row=raw as Dictionary<string,object>;
                    object field;
                    if (row==null || !row.TryGetValue("File",out field) || !(field is string)) continue;
                    string path=Resolve((string)field);
                    if (!File.Exists(path))
                    {
                        string file=Path.GetFileName(path);
                        path=UniqueFile(file);
                        if (path==null) { MissingMotions.Add(file); continue; }
                        LinkedFiles++;
                    }
                    AddExpression(path,row.TryGetValue("Name",out field) ? field as string : null);
                }
            if (companions.FindAll(p=>p.EndsWith(".model3.json",StringComparison.OrdinalIgnoreCase)).Count>1) return;
            foreach (var file in companions)
                if (file.EndsWith(".exp3.json",StringComparison.OrdinalIgnoreCase) &&
                    !expressions.ContainsKey(file) && UniqueFile(Path.GetFileName(file))!=null)
                {
                    AddExpression(file,null);
                    LinkedFiles++;
                }
        }

        private void AddExpression(string file,string name)
        {
            if (expressions.ContainsKey(file)) return;
            if (string.IsNullOrWhiteSpace(name)) name=Regex.Replace(Path.GetFileName(file),@"\.exp3\.json$","",RegexOptions.IgnoreCase);
            string label="表情 · "+name;
            if (expressions.ContainsValue(label)) label+=" ("+(expressions.Count+1)+")";
            expressions.Add(file,label);
            Clips.Add(new Clip { Label=label, Path=file });
        }
        private int activeParameter = -1;
        private float destination;
        private const float PressDuration = 1.6f;

        // Mogador's idle provides two persistent scene controls. Other clips include
        // placeholder zeros for both, independently of the animated fade (Param259).
        private int sceneAngle = -1, sceneSwitch = -1;
        private float idleAngle, idleSwitch;

        private void ReadSceneControls()
        {
            int angle, toggle;
            if (!parameterIds.TryGetValue("ParamAngleX1", out angle) ||
                !parameterIds.TryGetValue("touch_drag45", out toggle) ||
                !parameterIds.ContainsKey("Param259") ||
                !HasDrawable("ArtMesh1385") || !HasDrawable("ArtMesh1410")) return;
            var idle = Clips.Find(c => string.Equals(c.Label, "idle", StringComparison.OrdinalIgnoreCase));
            if (idle == null) return;
            var curves = LoadMotion(idle.Path).Curves;
            var angleCurve = curves.Find(c => c.Target == "Parameter" && c.Id == "ParamAngleX1");
            var switchCurve = curves.Find(c => c.Target == "Parameter" && c.Id == "touch_drag45");
            if (angleCurve == null || switchCurve == null) return;
            idleAngle = angleCurve.Sample(0);
            idleSwitch = switchCurve.Sample(0);
            if (idleAngle != 3 || idleSwitch != 7) return;
            sceneAngle = angle;
            sceneSwitch = toggle;
        }

        // Some TouchDrag areas drive a model parameter directly, with no motion file.
        private void ReadTouchParameters()
        {
            foreach (string id in DrawableIds)
            {
                if (string.IsNullOrEmpty(id) || !id.StartsWith("TouchDrag", StringComparison.OrdinalIgnoreCase)) continue;
                string action = "touch_drag" + id.Substring("TouchDrag".Length);
                int index;
                if (!parameterIds.TryGetValue(action, out index) || InteractionProfile.Find(this, action).Length != 0) continue;
                parameterClips.Add(action, index);
                Clips.Add(new Clip { Label = action });
            }
        }

        // A parameter with an explicit switch label in the editor metadata
        // should stay at its new endpoint instead of playing a momentary press.
        private readonly Dictionary<string, TouchSwitch> namedSwitches =
            new Dictionary<string, TouchSwitch>(StringComparer.OrdinalIgnoreCase);

        private unsafe void ReadNamedSwitches(string relative)
        {
            if (parameterClips.Count == 0 || string.IsNullOrWhiteSpace(relative)) return;
            object entries;
            try
            {
                string path = Resolve(relative);
                if (!File.Exists(path) || !Json(path).TryGetValue("Parameters", out entries) || !(entries is IList)) return;
            }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            catch (ArgumentException) { return; }
            catch (InvalidOperationException) { return; }
            catch (InvalidDataException) { return; }

            float* low = (float*)Data("ParameterMinimumValues");
            float* high = (float*)Data("ParameterMaximumValues");
            foreach (var entry in (IList)entries)
            {
                var item = entry as Dictionary<string, object>;
                object id, name;
                int index;
                if (item == null || !item.TryGetValue("Id", out id) || !(id is string) ||
                    !parameterClips.TryGetValue((string)id, out index) || !item.TryGetValue("Name", out name) ||
                    !Regex.IsMatch(Convert.ToString(name), "开关|toggle|switch", RegexOptions.IgnoreCase)) continue;
                if (low[index] >= high[index] || (initial[index] != low[index] && initial[index] != high[index])) continue;
                namedSwitches[(string)id] = new TouchSwitch {
                    Parameter = (string)id, Target = initial[index] == low[index] ? high[index] : low[index],
                    ResetOn = new string[0]
                };
            }
        }

        public TouchSwitch NamedSwitch(TouchZone zone)
        {
            if (!zone.IsDrag() || string.IsNullOrEmpty(zone.Click) || !string.IsNullOrEmpty(zone.Cue)) return null;
            string action = "touch_drag" + zone.Drawable.Substring("TouchDrag".Length);
            TouchSwitch rule;
            return action == zone.Click && namedSwitches.TryGetValue(action, out rule) ? rule : null;
        }

        // Some switches move a weighted horizontal physics input instead of a drawable.
        // Follow the model's particle chain and layer the response over the sampled motion.
        private sealed class TouchStrand
        {
            private sealed class Input
            {
                public int Index;
                public float Weight, Low, High;
            }

            private sealed class Particle
            {
                public float X, Y, Vx, Vy, Radius, Mobility, Delay, Acceleration;
            }

            private sealed class Output
            {
                public int Index, Vertex;
                public float Scale, Minimum, Maximum;
            }

            private readonly List<Input> inputs = new List<Input>();
            private readonly List<Particle> particles = new List<Particle>();
            private readonly List<Output> outputs = new List<Output>();
            private readonly List<int> controls = new List<int>();
            private float remainder, lastX;
            private bool running;

            public static unsafe TouchStrand Read(CubismModel owner, Dictionary<string, object> setting,
                IList sources, IList destinations)
            {
                object vertices, normalization;
                if (!setting.TryGetValue("Vertices", out vertices) || !(vertices is IList) ||
                    !setting.TryGetValue("Normalization", out normalization)) return null;
                var norm = normalization as Dictionary<string, object>;
                object position;
                if (norm == null || !norm.TryGetValue("Position", out position)) return null;
                var range = position as Dictionary<string, object>;
                if (range == null) return null;
                var strand = new TouchStrand();
                float* low = (float*)owner.Data("ParameterMinimumValues");
                float* high = (float*)owner.Data("ParameterMaximumValues");
                float span = Convert.ToSingle(range["Maximum"]) - Convert.ToSingle(range["Minimum"]);
                foreach (var entry in sources)
                {
                    var row = entry as Dictionary<string, object>;
                    string id = PhysicsId(entry, "Source");
                    int index;
                    if (id == null || !owner.parameterIds.TryGetValue(id, out index) ||
                        (string)row["Type"] != "X" || high[index] <= low[index]) return null;
                    if (id.StartsWith("touch_drag", StringComparison.OrdinalIgnoreCase))
                        strand.controls.Add(index);
                    float weight = Convert.ToSingle(row["Weight"]) * .01f * span;
                    if (!Convert.ToBoolean(row["Reflect"])) weight = -weight;
                    strand.inputs.Add(new Input { Index = index, Low = low[index], High = high[index], Weight = weight });
                }
                if (strand.controls.Count == 0) return null;
                foreach (var entry in (IList)vertices)
                {
                    var row = entry as Dictionary<string, object>;
                    if (row == null) return null;
                    float radius = Convert.ToSingle(row["Radius"]);
                    float delay = Convert.ToSingle(row["Delay"]) * .5f;
                    if (strand.particles.Count > 0 && (radius <= 0 || delay <= 0)) return null;
                    strand.particles.Add(new Particle {
                        Radius = radius, Delay = delay, Mobility = Convert.ToSingle(row["Mobility"]),
                        Acceleration = Convert.ToSingle(row["Acceleration"])
                    });
                }
                foreach (var entry in destinations)
                {
                    var row = entry as Dictionary<string, object>;
                    string id = PhysicsId(entry, "Destination");
                    int index;
                    if (id == null || !owner.parameterIds.TryGetValue(id, out index) || (string)row["Type"] != "Angle") continue;
                    int vertex = Convert.ToInt32(row["VertexIndex"]);
                    if (vertex < 1 || vertex >= strand.particles.Count) continue;
                    float scale = Convert.ToSingle(row["Scale"]) * Convert.ToSingle(row["Weight"]) * .01f;
                    if (Convert.ToBoolean(row["Reflect"])) scale = -scale;
                    strand.outputs.Add(new Output {
                        Index = index, Vertex = vertex, Scale = scale, Minimum = low[index], Maximum = high[index]
                    });
                }
                return strand.outputs.Count > 0 ? strand : null;
            }

            private void Step(float x)
            {
                particles[0].X = x;
                for (int i = 1; i < particles.Count; i++)
                {
                    Particle parent = particles[i - 1], p = particles[i];
                    float dx = p.X - parent.X + p.Vx * p.Delay;
                    float dy = p.Y - parent.Y + (p.Vy + p.Acceleration * p.Delay) * p.Delay;
                    float length = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (length < .00001f) { dx = 0; dy = length = 1; }
                    float nextX = parent.X + p.Radius * dx / length;
                    float nextY = parent.Y + p.Radius * dy / length;
                    p.Vx = (nextX - p.X) * p.Mobility / p.Delay;
                    p.Vy = (nextY - p.Y) * p.Mobility / p.Delay;
                    p.X = nextX;
                    p.Y = nextY;
                }
            }

            private float Angle(int i)
            {
                if (i == 0) return 0;
                Particle a = particles[i - 1], b = particles[i];
                return (float)Math.Atan2(b.X - a.X, b.Y - a.Y);
            }

            public unsafe void Apply(float* values, Dictionary<int, ControlValue> switches, int preview, float elapsed)
            {
                if (!controls.Contains(preview) && !controls.Exists(switches.ContainsKey))
                {
                    running = false;
                    return;
                }
                float x = 0;
                foreach (Input input in inputs)
                    x += input.Weight * ((values[input.Index] - input.Low) / (input.High - input.Low) - .5f);
                if (!running)
                {
                    float y = 0;
                    foreach (Particle p in particles)
                    {
                        y += p.Radius;
                        p.X = x;
                        p.Y = y;
                        p.Vx = p.Vy = 0;
                    }
                    running = true;
                    lastX = x;
                    remainder = 0;
                }
                // Integrate at 60 Hz, independently of repaint frequency.
                remainder += Math.Min(elapsed, .25f) * 60;
                int frames = (int)remainder;
                remainder -= frames;
                for (int i = 1; i <= frames; i++) Step(lastX + (x - lastX) * i / frames);
                if (frames > 0) lastX = x;
                foreach (Output output in outputs)
                {
                    float angle = Angle(output.Vertex - 1) - Angle(output.Vertex);
                    float v = values[output.Index] + angle * output.Scale;
                    values[output.Index] = Math.Min(output.Maximum, Math.Max(output.Minimum, v));
                }
            }
        }

        private readonly List<TouchStrand> touchStrands = new List<TouchStrand>();
        private float physicsTime;

        // Single-input touch switches can drive a second set of parameters through
        // physics3. Preview their endpoints using the destination's native range.
        private readonly Dictionary<int, List<int>> switchOutputs = new Dictionary<int, List<int>>();

        private void ReadSwitchOutputs(string file)
        {
            if (!File.Exists(file)) return;
            object settings;
            try
            {
                if (!Json(file).TryGetValue("PhysicsSettings", out settings) || !(settings is IList)) return;
            }
            catch (ArgumentException) { return; }
            catch (InvalidOperationException) { return; }
            foreach (var value in (IList)settings)
            {
                var item = value as Dictionary<string, object>;
                object input, output;
                if (item == null || !item.TryGetValue("Input", out input) || !item.TryGetValue("Output", out output)) continue;
                var list = input as IList;
                if (list == null || list.Count == 0 || !(output is IList)) continue;
                if (list.Count > 1)
                {
                    try
                    {
                        TouchStrand strand = TouchStrand.Read(this, item, list, (IList)output);
                        if (strand != null) touchStrands.Add(strand);
                    }
                    catch (KeyNotFoundException) { /* Incomplete optional physics group. */ }
                    catch (InvalidCastException) { }
                    catch (FormatException) { }
                    catch (OverflowException) { }
                    continue;
                }
                string source = PhysicsId(list[0], "Source");
                int index;
                if (source == null || !source.StartsWith("touch_drag", StringComparison.OrdinalIgnoreCase) ||
                    !parameterIds.TryGetValue(source, out index)) continue;
                foreach (var entry in (IList)output)
                {
                    string target = PhysicsId(entry, "Destination");
                    int targetIndex;
                    if (target == null || !parameterIds.TryGetValue(target, out targetIndex)) continue;
                    List<int> outputs;
                    if (!switchOutputs.TryGetValue(index, out outputs))
                        switchOutputs[index] = outputs = new List<int>();
                    outputs.Add(targetIndex);
                }
            }
        }

        private static string PhysicsId(object entry, string key)
        {
            var row = entry as Dictionary<string, object>;
            object reference, id;
            if (row == null || !row.TryGetValue(key, out reference)) return null;
            var target = reference as Dictionary<string, object>;
            return target != null && target.TryGetValue("Id", out id) ? id as string : null;
        }

        private sealed class ControlValue
        {
            public TouchSwitch Rule;
            public float From, Value, To, Elapsed, Duration;
            public float? DragStart;
            public float Remaining;
            public int Step;

            public void SnapIndex()
            {
                float[] steps = Rule.Steps;
                for (int i = 0; i < steps.Length; i++)
                    if (Math.Abs(steps[i] - Value) < Math.Abs(steps[Step] - Value)) Step = i;
            }

            public void Move(float target)
            {
                DragStart = null;
                From = Value;
                To = target;
                Elapsed = 0;
                Duration = Rule.Seconds > 0 ? Rule.Seconds : .42f;
            }

            public void Advance(float seconds)
            {
                if (Value == To) return;
                Elapsed += seconds;
                float t = Math.Min(1, Elapsed / Duration);
                Value = t >= 1 ? To : From + (To - From) * t * t * (3 - 2 * t);
            }
        }

        private readonly Dictionary<int, ControlValue> switches = new Dictionary<int, ControlValue>();
        private sealed class SequenceValue
        {
            public bool ReceivedEvent;
            public int Index, Mode;
            public float Value, Target, Velocity, Smooth;

            public void Advance(float seconds)
            {
                if (seconds <= 0 || Value == Target) return;
                if (Smooth <= 0) { Value = Target; Velocity = 0; return; }
                // Critically damped response, with a stable approximation for long frames.
                float omega = 2 / Math.Max(.0001f, Smooth);
                float x = omega * seconds;
                float decay = 1 / (1 + x + .48f * x * x + .235f * x * x * x);
                float difference = Value - Target;
                float change = (Velocity + omega * difference) * seconds;
                Velocity = (Velocity - omega * change) * decay;
                float next = Target + (difference + change) * decay;
                if ((Target - Value > 0) == (next > Target) || Math.Abs(next - Target) <= .0001f)
                { Value = Target; Velocity = 0; }
                else Value = next;
            }
        }

        private sealed class SequenceStage
        {
            public string Id;
            public readonly List<SequenceValue> Values = new List<SequenceValue>();
        }

        // Contributions are independent of the sampled pose. In particular, additive
        // and multiplicative stages must never start from last frame's composed value.
        private readonly List<SequenceStage> sequenceStages = new List<SequenceStage>();
        private readonly HashSet<int> sequenceParameters = new HashSet<int>();
        private readonly Dictionary<LiveRule, SequenceValue> listenerValues = new Dictionary<LiveRule, SequenceValue>();

        internal InteractionBoard Board;
        internal unsafe void SetBoardMark(string parameter, int mark)
        {
            int index;
            if (parameterIds.TryGetValue(parameter, out index))
                ((float*)parameters)[index] = mark;
        }

        private string listenerIdle;
        internal void ClearListenerValues()
        {
            listenerIdle = SelectedLabel;
            listenerValues.Clear();
        }

        internal void ConfigureListeners(IEnumerable<LiveRule> rules)
        {
            var active = new HashSet<LiveRule>(rules);
            foreach (var rule in listenerValues.Keys.ToArray())
                if (!active.Contains(rule)) listenerValues.Remove(rule);
            foreach (var rule in active)
            {
                int index;
                var listener = rule.Listener;
                if (listenerValues.ContainsKey(rule) || listener == null ||
                    !parameterIds.TryGetValue(rule.Parameter, out index)) continue;
                float start = listener.Start ?? rule.StartValue ?? initial[index];
                float smooth = listener.Smooth ?? rule.Smooth ?? 0;
                if (float.IsNaN(start) || float.IsInfinity(start)) continue;
                listenerValues[rule] = new SequenceValue { Index = index,
                    Mode = listener.Mode == 2 || listener.Mode == 3 ? listener.Mode.Value : 1,
                    Value = start, Target = start,
                    Smooth = float.IsNaN(smooth) || float.IsInfinity(smooth) ? 0 : Math.Max(0, smooth / 1000) };
            }
        }

        internal bool HasClickCounter(string parameter, string drawable)
        {
            return listenerValues.Keys.Any(r => r.Parameter == parameter && r.Listener.Type == 2 &&
                r.Listener.Changes != null && r.Listener.Changes.Any(c => c != null && c.Operation == 1 &&
                c.Names != null && c.Names.Contains(drawable, StringComparer.OrdinalIgnoreCase)));
        }

        internal float CounterTarget(string parameter, float fallback)
        {
            foreach (var pair in listenerValues)
                if (pair.Key.Parameter == parameter && pair.Key.Listener.Type == 2 && pair.Value.ReceivedEvent)
                    return pair.Value.Target;
            return fallback;
        }

        internal void ListenerEvent(int eventType, string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            foreach (var pair in listenerValues)
            {
                var rule = pair.Key;
                var listener = rule.Listener;
                if (listener.Type != eventType || listener.Changes == null) continue;
                foreach (var change in listener.Changes)
                {
                    if (change == null || change.Names == null || change.Index > 1 ||
                        !change.Names.Contains(name, StringComparer.OrdinalIgnoreCase) ||
                        float.IsNaN(change.Value) || float.IsInfinity(change.Value)) continue;
                    float target;
                    if (change.Operation == 1) target = pair.Value.Target + change.Value;
                    else if (change.Operation == 2) target = change.Value;
                    else continue;
                    if (float.IsNaN(target) || float.IsInfinity(target)) continue;
                    if (listener.DragDirect == 1 && target < 0 || listener.DragDirect == 2 && target > 0) target = 0;
                    if (listener.RangeAbs == true) target = Math.Abs(target);
                    var range = rule.Bounds ?? rule.Range;
                    if (range == null || range.Length != 2 || float.IsNaN(range[0]) || float.IsNaN(range[1]) ||
                        float.IsInfinity(range[0]) || float.IsInfinity(range[1]) || range[0] > range[1]) continue;
                    target = Math.Max(range[0], Math.Min(range[1], target));
                    pair.Value.ReceivedEvent = true;
                    pair.Value.Target = target;
                    pair.Value.Velocity = 0;
                    if (pair.Value.Smooth <= 0) pair.Value.Value = target;
                    Engine.ApplyRange(listener, target);
                }
            }
        }

        private unsafe void ApplyListenerValues()
        {
            foreach (var value in listenerValues.Values)
            {
                // Until the first matching event, the motion owns the parameter.
                if (!value.ReceivedEvent) continue;
                // Explicit switches, sequence channels and the active parameter
                // preview are composed later and retain control of their values.
                if (sequenceParameters.Contains(value.Index) || switches.ContainsKey(value.Index) || activeParameter == value.Index) continue;
                Engine.Write(value.Index, value.Mode, value.Value, 1);
            }
        }

        internal void SetSequenceStage(LiveRule rule, int zeroBasedIndex, bool immediate)
        {
            if (rule == null || string.IsNullOrEmpty(rule.Id)) return;
            var stage = sequenceStages.Find(s => s.Id == rule.Id);
            if (stage == null)
            {
                stage = new SequenceStage { Id = rule.Id };
                sequenceStages.Add(stage);
            }
            var previous = new List<SequenceValue>(stage.Values);
            stage.Values.Clear();
            if (rule.Relations != null)
                for (int i = 0; i < rule.Relations.Length; i++)
                {
                    var relation = rule.Relations[i];
                    int index;
                    if (relation == null || string.IsNullOrEmpty(relation.Parameter) ||
                        !parameterIds.TryGetValue(relation.Parameter, out index)) continue;
                    float target = relation.Values != null && zeroBasedIndex >= 0 &&
                        zeroBasedIndex < relation.Values.Length ? relation.Values[zeroBasedIndex] : 0;
                    if (float.IsNaN(target) || float.IsInfinity(target)) continue;
                    var range = relation.Range;
                    if (range != null && range.Length >= 2 && !float.IsNaN(range[0]) && !float.IsNaN(range[1]))
                        target = Math.Max(Math.Min(range[0], range[1]), Math.Min(Math.Max(range[0], range[1]), target));
                    // Game modes: 1 override, 2 additive, 3 multiplicative; zero defaults to override.
                    int mode = relation.Mode == 2 || relation.Mode == 3 ? relation.Mode.Value : 1;
                    var value = previous.Find(v => v.Index == index && v.Mode == mode);
                    if (value != null) previous.Remove(value);
                    else value = new SequenceValue { Index = index, Mode = mode,
                        Value = mode == 2 ? 0 : mode == 3 ? 1 : initial[index] };
                    value.Target = target;
                    float smooth = relation.Smooth ?? rule.Smooth ?? 0;
                    value.Smooth = float.IsNaN(smooth) || float.IsInfinity(smooth) ? 0 : Math.Max(0, smooth / 1000);
                    if (immediate || value.Smooth <= 0) { value.Value = target; value.Velocity = 0; }
                    stage.Values.Add(value);
                }
            if (stage.Values.Count == 0) sequenceStages.Remove(stage);
            sequenceParameters.Clear();
            foreach (var active in sequenceStages)
                foreach (var value in active.Values) sequenceParameters.Add(value.Index);
        }

        internal void ClearSequenceStages()
        {
            sequenceStages.Clear();
            sequenceParameters.Clear();
        }

        private unsafe void ApplySequenceStages()
        {
            foreach (var stage in sequenceStages)
                foreach (var value in stage.Values)
                {
                    Engine.Write(value.Index, value.Mode, value.Value, long.MaxValue);
                }
        }

        public string IdleLabel { get; set; }

        public bool HasDrawable(string id)
        {
            return DrawableIndex(id) >= 0;
        }

        internal int DrawableIndex(string id)
        {
            int index;
            return !string.IsNullOrEmpty(id) && drawableIndices.TryGetValue(id, out index) ? index : -1;
        }

        public bool HasParameter(string id)
        {
            return !string.IsNullOrEmpty(id) && parameterIds.ContainsKey(id);
        }

        internal unsafe bool TryReadParameter(string id, out float value)
        {
            value = 0;
            int index;
            if (parameters == IntPtr.Zero || string.IsNullOrEmpty(id) || !parameterIds.TryGetValue(id, out index))
                return false;
            value = ((float*)parameters)[index];
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public unsafe float[] ParameterStops(string id, float[] values)
        {
            int index=parameterIds[id];
            float min=((float*)Data("ParameterMinimumValues"))[index];
            float max=((float*)Data("ParameterMaximumValues"))[index];
            var stops=new SortedSet<float>();
            foreach (float value in values) stops.Add(Math.Max(min,Math.Min(max,value)));
            if (initial[index]>stops.Min && initial[index]<stops.Max) stops.Add(initial[index]);
            return new List<float>(stops).ToArray();
        }

        private unsafe ControlValue ControlFor(TouchSwitch rule)
        {
            int index;
            if (!parameterIds.TryGetValue(rule.Parameter, out index)) return null;
            ControlValue value;
            if (!switches.TryGetValue(index, out value))
            {
                float start = rule.KeepPosition ? ((float*)parameters)[index] : initial[index];
                value = new ControlValue { Rule = rule, Value = start, To = start };
                if (rule.Steps != null) value.Step = DragTrackState.Nearest(rule.Steps, start, 1);
                if (rule.KeepPosition && rule.Steps != null) value.SnapIndex();
                switches.Add(index, value);
            }
            return value;
        }

        internal void ChargeParameter(LiveRule rule, float seconds, bool release)
        {
            if (seconds < 0 || float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
            int index;
            if (!parameterIds.TryGetValue(rule.Parameter, out index)) return;
            float[] stops = rule.Range;
            ControlValue value;
            if (!switches.TryGetValue(index, out value))
            {
                // A charge starts at the first stop, independent of any motion
                // curve sharing this parameter while the hold begins.
                var control = new TouchSwitch { Parameter = rule.Parameter, KeepPosition = true,
                    ResetOn = rule.ResetActions ?? new string[0] };
                switches[index] = value = new ControlValue { Rule = control, Value = stops[0], To = stops[0] };
            }
            if (!value.DragStart.HasValue) value.DragStart = value.Value;
            float target = Math.Max(stops[0], Math.Min(stops.Last(), value.DragStart.Value + seconds / rule.ChargeSeconds));
            if (release)
            {
                if (rule.SnapMode == 2) target = stops.Last(x => x <= target);
                else if (rule.SnapMode == 3) target = stops.First(x => x >= target);
                else target = stops.OrderBy(x => Math.Abs(target - x)).First();
                value.DragStart = null;
            }
            value.Value = value.To = target;
        }

        // Measure the distance travelled by the driving parameter, including
        // changes of direction. A stationary pointer contributes nothing.
        internal bool AccumulateMovement(LiveRule input, LiveRule rule, float offset, bool finished)
        {
            var source = ControlFor(new TouchSwitch { Parameter=input.Parameter, KeepPosition=true });
            var output = ControlFor(new TouchSwitch { Parameter=rule.Parameter, KeepPosition=true,
                ResetOn=rule.MoveThreshold.HasValue ? null : new string[0] });
            if (source == null || output == null) return false;
            if (!source.DragStart.HasValue) source.DragStart = source.Value;
            float low=input.Range[0], high=input.Range.Last();
            float next=Math.Max(low, Math.Min(high, source.DragStart.Value + offset * (high-low)));
            float distance=Math.Abs(next-source.Value);
            source.Value=source.To=next;
            output.Value=output.To=Math.Min(rule.Range.Last(),Math.Max(rule.Range[0],output.Value + distance*rule.MoveRate));
            bool hit=rule.MoveThreshold.HasValue && distance>0 &&
                Math.Abs(output.Value-rule.MoveThreshold.Value)<=Math.Abs(rule.MoveThreshold.Value)*.1f;
            if (finished || hit) source.DragStart = null;
            if (hit)
            {
                switches.Remove(parameterIds[input.Parameter]);
                switches.Remove(parameterIds[rule.Parameter]);
            }
            return hit;
        }

        internal void SetTimedParameter(LiveRule rule)
        {
            var value=ControlFor(new TouchSwitch { Parameter=rule.Parameter, KeepPosition=true, ResetOn=new string[0] });
            if (value == null) return;
            value.Value=value.To=rule.AtValue;
            value.Remaining=rule.RevertSeconds;
        }

        public bool ToggleParameter(TouchSwitch rule)
        {
            var value = ControlFor(rule);
            if (value == null) return false;
            if (rule.Steps != null && rule.Steps.Length > 1)
            {
                value.Step = (value.Step + 1) % rule.Steps.Length;
                value.Move(rule.Steps[value.Step]);
            }
            else
            {
                value.Step = 1 - value.Step;
                value.Move(value.Step == 0 ? initial[parameterIds[rule.Parameter]] : rule.Target);
            }
            return true;
        }

        public void DragParameter(TouchSwitch rule, float offset, bool finished)
        {
            var value = ControlFor(rule);
            if (value == null || rule.Steps == null || rule.Steps.Length < 2) return;
            var steps = rule.Steps;
            float range = steps[steps.Length - 1] - steps[0];
            if (!value.DragStart.HasValue) value.DragStart = value.Value;
            float target = value.DragStart.Value + offset * range;
            if (!rule.KeepPosition && value.Step == 0 && target < steps[0])
                target = steps[0] + Math.Abs(offset * range);
            value.Value = value.To = Math.Max(steps[0], Math.Min(steps[steps.Length - 1], target));
            if (!finished) return;
            value.SnapIndex();
            value.Move(steps[value.Step]);
        }

        internal void CancelParameterDrag()
        {
            foreach (var value in switches.Values)
            {
                if (!value.DragStart.HasValue) continue;
                value.DragStart = null;
                if (value.Rule.Steps == null || value.Rule.Steps.Length == 0) continue;
                value.SnapIndex();
                value.Move(value.Rule.Steps[value.Step]);
            }
        }

        public bool ControlsMoving
        {
            get
            {
                foreach (var control in switches.Values)
                    if (control.Value != control.To) return true;
                foreach (var stage in sequenceStages)
                    foreach (var value in stage.Values)
                        if (value.Value != value.Target) return true;
                return false;
            }
        }

        public void AdvanceControls(float seconds)
        {
            foreach (var pair in switches)
            {
                var value = pair.Value;
                value.Advance(seconds);
                if (value.Remaining > 0 && (value.Remaining -= seconds) <= 0)
                    value.Move(initial[pair.Key]);
            }
            if (!float.IsNaN(seconds) && !float.IsInfinity(seconds))
            {
                foreach (var stage in sequenceStages)
                    foreach (var value in stage.Values) value.Advance(seconds);
                foreach (var value in listenerValues.Values) value.Advance(seconds);
            }
            if (Engine != null) Engine.Step(seconds);
            physicsTime += seconds;
        }

        public void ClearSwitches()
        {
            switches.Clear();
            idleTrail.Clear();
        }

        public void ResetForAction(string action, InteractionStates states)
        {
            if (Board != null && !string.Equals(action, SelectedLabel, StringComparison.OrdinalIgnoreCase)) Board.Reset();
            if (IsIdle(action) && !string.Equals(listenerIdle, action, StringComparison.OrdinalIgnoreCase))
            {
                listenerIdle = action;
                foreach (var listener in listenerValues)
                    if (listener.Key.Listener.ResetOnIdleChange)
                    {
                        listener.Value.Value = listener.Value.Target = listener.Key.Listener.Start ?? initial[listener.Value.Index];
                        listener.Value.Velocity = 0;
                        listener.Value.ReceivedEvent = false;
                    }
            }
            // Some motions omit a control that the current idle supplies (e.g. a sliding door).
            if (states != null && states.Switches != null)
                foreach (var rule in states.Switches.Values)
                    if (rule.KeepPosition && rule.PreserveOn != null && Array.IndexOf(rule.PreserveOn, action) >= 0)
                        ControlFor(rule);
            var expired = new List<int>();
            foreach (var pair in switches)
            {
                var resets = pair.Value.Rule.ResetOn;
                if (resets != null && Array.IndexOf(resets, action) >= 0) expired.Add(pair.Key);
            }
            foreach (int index in expired) switches.Remove(index);
        }

        public void FinishTransition()
        {
            var expired = new List<int>();
            foreach (var pair in switches)
                if (pair.Value.Rule.ResetOn == null) expired.Add(pair.Key);
            foreach (int index in expired) switches.Remove(index);
        }

        public bool IsParameter(string name)
        {
            return !string.IsNullOrEmpty(name) && parameterClips.ContainsKey(name);
        }

        public static bool IsIdle(string label)
        {
            return !string.IsNullOrEmpty(label) && Regex.IsMatch(label, @"^idle[0-9]*$", RegexOptions.IgnoreCase);
        }

        // Keep only the first pose of visited idles. A back button can have a
        // different number from the menu it returns to.
        private readonly Dictionary<string, Dictionary<string, float>> idlePoses =
            new Dictionary<string, Dictionary<string, float>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> idleTrail = new List<string>();

        // A named pose can start partway through a parameter-only cycle.
        internal int SequencePose(LiveRule rule)
        {
            Dictionary<string, float> pose;
            if (string.IsNullOrEmpty(SelectedLabel) || !idlePoses.TryGetValue(SelectedLabel, out pose) ||
                rule.Relations == null || Array.Exists(rule.Sequence, a => !string.IsNullOrEmpty(a))) return -1;
            foreach (var relation in rule.Relations)
            {
                float start;
                if (relation == null || relation.Mode != 1 || relation.Values == null ||
                    string.IsNullOrEmpty(relation.Parameter) || !pose.TryGetValue(relation.Parameter, out start)) continue;
                int index = Array.FindIndex(relation.Values, v => Math.Abs(start - v) < .001f);
                if (index >= 0 && index < rule.Sequence.Length) return index;
            }
            return -1;
        }

        private void RememberIdle(string label)
        {
            if (!IsIdle(label)) return;
            if (label.Equals("idle", StringComparison.OrdinalIgnoreCase)) idleTrail.Clear();
            int previous = idleTrail.IndexOf(label);
            if (previous >= 0) idleTrail.RemoveRange(previous, idleTrail.Count - previous);
            idleTrail.Add(label);
            if (idlePoses.ContainsKey(label)) return;
            var pose = new Dictionary<string, float>();
            foreach (var curve in motion.Curves)
                if (curve.Target == "Parameter" && parameterIds.ContainsKey(curve.Id))
                    pose[curve.Id] = curve.Sample(0);
            idlePoses.Add(label, pose);
        }

        // A branch can have several more transitions than waiting poses. The
        // numeric suffix is then a poor predictor of which controls come next.
        private sealed class IdlePose
        {
            public string Label;
            public readonly Dictionary<string, float> Start = new Dictionary<string, float>();
            public readonly Dictionary<string, float> Stable = new Dictionary<string, float>();
        }

        private sealed class PoseIndex
        {
            public readonly List<IdlePose> Poses = new List<IdlePose>();
            public readonly HashSet<string> Selectors = new HashSet<string>();

            public void FindSelectors()
            {
                if (Poses.Count < 2) return;
                // A value held throughout every loop but different between
                // loops can identify the page even during a large pose change.
                foreach (var pair in Poses[0].Stable)
                {
                    bool varied = false, shared = true;
                    foreach (var pose in Poses)
                    {
                        float value;
                        if (!pose.Stable.TryGetValue(pair.Key, out value)) { shared = false; break; }
                        if (Math.Abs(value - pair.Value) > .001f) varied = true;
                    }
                    if (shared && varied) Selectors.Add(pair.Key);
                }
            }
        }

        private Task<PoseIndex> poseIndex;
        private volatile bool stopIndex;

        public void PrepareIdleIndex(InteractionStates states)
        {
            if (poseIndex != null) return;
            var waits = Clips.FindAll(c => IsIdle(c.Label) && !string.IsNullOrEmpty(c.Path));
            if (waits.Count < 2 || !Clips.Exists(c =>
                c.Label.StartsWith("touch_idle", StringComparison.OrdinalIgnoreCase) &&
                (states == null || states.After == null || !states.After.ContainsKey(c.Label)))) return;
            // The worker only reads motion files. Never animate the live model
            // or replace its current clip to inspect another pose.
            poseIndex = Task.Run(() =>
            {
                var index = new PoseIndex();
                foreach (var clip in waits)
                {
                    if (stopIndex) break;
                    try
                    {
                        var pose = new IdlePose { Label = clip.Label };
                        foreach (var curve in new Motion(clip.Path).Curves)
                        {
                            if (curve.Target != "Parameter") continue;
                            float value = curve.Sample(0);
                            pose.Start[curve.Id] = value;
                            if (curve.IsConstant(value)) pose.Stable[curve.Id] = value;
                        }
                        index.Poses.Add(pose);
                    }
                    catch (Exception ex)
                    {
                        // An optional, damaged motion must not disable other actions.
                        System.Diagnostics.Debug.WriteLine(ex.Message);
                    }
                }
                index.FindSelectors();
                return index;
            });
        }

        private string MatchIdle()
        {
            if (poseIndex == null || poseIndex.Status != TaskStatus.RanToCompletion) return null;
            var index = poseIndex.Result;
            if (index.Poses.Count < 2) return null;
            var end = new Dictionary<string, float>();
            foreach (var curve in motion.Curves)
                if (curve.Target == "Parameter" && parameterIds.ContainsKey(curve.Id))
                    end[curve.Id] = curve.Sample(motion.Duration);
            string match = null, exact = null;
            int exactCount = 0;
            float best = float.MaxValue, second = float.MaxValue;
            foreach (var pose in index.Poses)
            {
                float fixedError = 0, allError = 0;
                int stable = 0, common = 0, selectors = 0, matched = 0;
                foreach (var entry in pose.Start)
                {
                    float v;
                    if (!end.TryGetValue(entry.Key, out v)) continue;
                    float error = Math.Min(1, Math.Abs(v - entry.Value));
                    allError += error;
                    common++;
                    if (!pose.Stable.ContainsKey(entry.Key)) continue;
                    fixedError += error;
                    stable++;
                    if (index.Selectors.Contains(entry.Key))
                    {
                        selectors++;
                        if (error <= .001f) matched++;
                    }
                }
                if (selectors >= 8 && selectors * 2 >= index.Selectors.Count && matched == selectors)
                {
                    exactCount++;
                    exact = pose.Label;
                }
                // Ignore sparse matches. Breathing, hair and blinking can be
                // out of phase, so only use them to separate close candidates.
                if (stable < 8 || common * 2 < pose.Start.Count || common * 2 < end.Count) continue;
                float score = fixedError / stable + .012f * allError / common;
                if (score < best)
                {
                    second = best;
                    best = score;
                    match = pose.Label;
                }
                else if (score < second) second = score;
            }
            if (best < .02f && second - best > .0001f) return match;
            // Only trust a unique match if transient parameters disagree.
            return exactCount == 1 ? exact : null;
        }

        public string InferNextIdle(string action)
        {
            if (motion == null || !Regex.IsMatch(action, @"^touch_idle[0-9]*$", RegexOptions.IgnoreCase))
                return null;
            string matched = MatchIdle();
            if (matched != null) return matched;
            string target = InteractionProfile.Find(this, action.Substring("touch_".Length));
            if (target.Length > 0) return target;

            var home = InteractionProfile.Find(this, "idle");
            if (home.Length == 0 || !idlePoses.ContainsKey(home)) return null;
            // Last resort for unnumbered returns: compare visited ancestors.
            string best = home;
            float bestDistance = PoseDistance(idlePoses[home]) * .85f;
            for (int i = idleTrail.Count - 2; i >= 0; i--)
            {
                string label = idleTrail[i];
                if (label == home) continue;
                float distance = PoseDistance(idlePoses[label]);
                if (distance < bestDistance)
                {
                    best = label;
                    bestDistance = distance;
                }
            }
            return best;
        }

        private float PoseDistance(Dictionary<string, float> pose)
        {
            int common = 0;
            float distance = 0;
            foreach (var curve in motion.Curves)
            {
                float value;
                if (curve.Target != "Parameter" || !pose.TryGetValue(curve.Id, out value)) continue;
                // Cap each difference so a rotating part cannot outweigh the whole pose.
                distance += Math.Min(1, Math.Abs(value - curve.Sample(motion.Duration)));
                common++;
            }
            return common == 0 ? float.PositiveInfinity : distance / common;
        }

        internal string SelectedLabel { get; private set; }

        public override float SelectClip(Clip clip)
        {
            PrepareMotionBase(clip);
            SelectedLabel = clip == null ? null : clip.Label;
            motion = null;
            expression.Clear();
            activeParameter = -1;
            if (clip!=null && clip.Path!=null && expressions.ContainsKey(clip.Path))
            {
                object rows;
                if (!Json(clip.Path).TryGetValue("Parameters",out rows) || !(rows is IList))
                    throw new InvalidDataException("表情文件缺少参数列表。");
                foreach (var raw in (IList)rows)
                {
                    var row=raw as Dictionary<string,object>;
                    object id,value,blend;
                    int index;
                    if (row==null || !row.TryGetValue("Id",out id) || !(id is string) ||
                        !parameterIds.TryGetValue((string)id,out index) || !row.TryGetValue("Value",out value)) continue;
                    expression.Add(new ExpressionValue { Index=index, Value=Convert.ToSingle(value),
                        Blend=row.TryGetValue("Blend",out blend) ? blend as string : "Add" });
                }
                var rest=Clips.Find(c=>c.Label==IdleLabel && IsIdle(c.Label)) ?? Clips.Find(c=>IsIdle(c.Label));
                if (rest!=null) motion=LoadMotion(rest.Path);
                return 3;
            }
            if (clip != null && IsParameter(clip.Label))
            {
                activeParameter = parameterClips[clip.Label];
                float minimum = ReadLimit("ParameterMinimumValues");
                float maximum = ReadLimit("ParameterMaximumValues");
                destination = maximum > initial[activeParameter] ? maximum : minimum;
                var idle = Clips.Find(c => c.Label == IdleLabel && !string.IsNullOrEmpty(c.Path) && !expressions.ContainsKey(c.Path));
                if (idle == null) idle = Clips.Find(c => !string.IsNullOrEmpty(c.Path) && !expressions.ContainsKey(c.Path));
                if (idle != null) motion = LoadMotion(idle.Path);
                return PressDuration;
            }
            if (clip != null)
            {
                motion = LoadMotion(clip.Path);
                RememberIdle(clip.Label);
            }
            return motion == null ? 0 : motion.Duration;
        }

        private readonly Dictionary<string, Motion> recent = new Dictionary<string, Motion>(StringComparer.OrdinalIgnoreCase);

        private Motion LoadMotion(string file)
        {
            Motion cached;
            if (recent.TryGetValue(file, out cached)) return cached;
            var result = new Motion(file);
            if (recent.Count >= 16) recent.Clear();
            recent.Add(file, result);
            return result;
        }

        private unsafe float ReadLimit(string key)
        {
            return ((float*)Data(key))[activeParameter];
        }

        private float[] motionValues, motionParts, previousParameters, previousParts, parameterFade, partFade;
        private readonly HashSet<int> persistentChannels = new HashSet<int>();
        private float[] baseValues, baseParts;
        private float sampleTime;
        private float motionOpacity = 1, previousOpacity, blendSeconds, blendStart, defaultFade;
        private readonly Dictionary<string,float> registrations = new Dictionary<string,float>(StringComparer.OrdinalIgnoreCase);
        private int[] repeats;
        private float[] minimums, maximums;
        private Motion effectMotion;
        private double effectClock;
        public bool IsBlending { get { return blendSeconds > 0; } }

        private void InitMotion()
        {
            baseValues = (float[])initial.Clone();
            baseParts = (float[])initialParts.Clone();
            motionValues = (float[])initial.Clone();
            motionParts = (float[])initialParts.Clone();
            previousParameters = new float[initial.Length];
            previousParts = new float[initialParts.Length];
            parameterFade = new float[initial.Length];
            partFade = new float[initialParts.Length];
            if (GetProcAddress(dll, "csmGetParameterRepeats") == IntPtr.Zero) return;
            IntPtr source = Bind<Access>("GetParameterRepeats")(model);
            if (source == IntPtr.Zero) return;
            repeats = new int[initial.Length];
            minimums = new float[initial.Length];
            maximums = new float[initial.Length];
            Marshal.Copy(source, repeats, 0, repeats.Length);
            Marshal.Copy(Data("ParameterMinimumValues"), minimums, 0, minimums.Length);
            Marshal.Copy(Data("ParameterMaximumValues"), maximums, 0, maximums.Length);
        }

        internal void AdvanceEffect(float seconds)
        {
            if (effectMotion != null && seconds > 0 && !float.IsInfinity(seconds))
                effectClock = (effectClock + seconds) % effectMotion.Duration;
        }

        internal void CrossFade(float startAt)
        {
            float seconds;
            if (!registrations.TryGetValue(SelectedLabel ?? "", out seconds))
                seconds = motion == null ? .16f : motion.FadeInTime ?? .16f;
            ConfigureBlend(seconds, startAt, true);
        }

        public void BeginBlend(float seconds, float startAt = 0)
        {
            ConfigureBlend(seconds, startAt, false);
        }

        private void ConfigureBlend(float seconds, float startAt, bool curves)
        {
            blendStart = startAt;
            defaultFade = blendSeconds = seconds;
            Array.Copy(motionValues, previousParameters, initial.Length);
            Array.Copy(motionParts, previousParts, initialParts.Length);
            previousOpacity = motionOpacity;
            for (int i = 0; i < parameterFade.Length; i++) parameterFade[i] = seconds;
            for (int i = 0; i < partFade.Length; i++) partFade[i] = seconds;
            if (curves && motion != null)
                foreach (var curve in motion.Curves)
                {
                    if (!curve.FadeInTime.HasValue) continue;
                    float fade = curve.FadeInTime.Value;
                    int index;
                    if (curve.Target == "Parameter" && parameterIds.TryGetValue(curve.Id, out index)) parameterFade[index] = fade;
                    else if (curve.Target == "PartOpacity" && partIds.TryGetValue(curve.Id, out index)) partFade[index] = fade;
                    else if (curve.Target == "Model" && curve.Id == "Opacity") defaultFade = fade;
                    else continue;
                    blendSeconds = Math.Max(blendSeconds, fade);
                }
        }

        private static float Ease(float fraction)
        {
            float t = Math.Max(0, Math.Min(1, fraction));
            return t * t * (3 - 2 * t);
        }

        internal static float Interpolate(float from, float to, float weight, float low, float high)
        {
            if (weight >= 1) return to;
            float width = high - low, delta = to - from;
            if (!(width > 0) || float.IsInfinity(width) || from < low || from > high || to < low || to > high)
                return from + delta * weight;
            if (delta > width / 2) delta -= width;
            else if (delta < -width / 2) delta += width;
            float value = from + delta * weight;
            return value < low ? value + width : value > high ? value - width : value;
        }

        private void BlendMotionOnly(float time)
        {
            if (!IsBlending) return;
            time -= blendStart;
            if (time >= blendSeconds) { blendSeconds = 0; return; }
            for (int i = 0; i < initial.Length; i++)
            {
                float w = parameterFade[i] <= 0 ? 1 : Ease(time / parameterFade[i]);
                bool circular = repeats != null && repeats[i] == 1;
                motionValues[i] = Interpolate(previousParameters[i], motionValues[i], w,
                    circular ? minimums[i] : 0, circular ? maximums[i] : 0);
            }
            for (int i = 0; i < initialParts.Length; i++)
                if (partFade[i] > 0)
                    motionParts[i] = previousParts[i] + (motionParts[i] - previousParts[i]) * Ease(time / partFade[i]);
            if (defaultFade > 0) motionOpacity = previousOpacity + (motionOpacity - previousOpacity) * Ease(time / defaultFade);
        }

        // Freeze only authored channels at a clip boundary. Re-sample the outgoing
        // curves so an interrupted fade, effect or user override cannot become a
        // permanent pose. Leave motionValues/Parts intact for the next crossfade.
        private void PrepareMotionBase(Clip next)
        {
            if (next == null || IsIdle(next.Label))
            {
                Array.Copy(initial, baseValues, initial.Length);
                Array.Copy(initialParts, baseParts, initialParts.Length);
            }
            else if (motion != null)
            {
                bool idle = IsIdle(SelectedLabel);
                foreach (var curve in motion.Curves)
                {
                    int index;
                    if (curve.Target == "Parameter" && parameterIds.TryGetValue(curve.Id, out index) &&
                        (idle || persistentChannels.Contains(index)))
                        baseValues[index] = curve.Sample(sampleTime);
                    else if (idle && curve.Target == "PartOpacity" && partIds.TryGetValue(curve.Id, out index))
                        baseParts[index] = curve.Sample(sampleTime);
                }
            }
            sampleTime = 0;
        }

        private void SampleMotion(float time)
        {
            sampleTime = time;
            Array.Copy(baseValues, motionValues, initial.Length);
            Array.Copy(baseParts, motionParts, initialParts.Length);
            motionOpacity = 1;
            if (motion == null) return;
            foreach (var curve in motion.Curves)
            {
                int index;
                if (curve.Target == "Parameter" && parameterIds.TryGetValue(curve.Id, out index))
                    motionValues[index] = curve.Sample(time);
                else if (curve.Target == "PartOpacity" && partIds.TryGetValue(curve.Id, out index))
                    motionParts[index] = curve.Sample(time);
                else if (curve.Target == "Model" && curve.Id == "Opacity") motionOpacity = curve.Sample(time);
            }
        }

        internal void SampleAtEnd()
        {
            if (motion != null && activeParameter < 0) SampleMotion(motion.Duration);
        }

        private unsafe void ApplyEffect()
        {
            if (effectMotion == null || effectMotion == motion) return;
            foreach (var curve in effectMotion.Curves)
            {
                int index;
                if (curve.Target == "Parameter" && parameterIds.TryGetValue(curve.Id, out index))
                    ((float*)parameters)[index] = curve.Sample((float)effectClock);
                else if (curve.Target == "PartOpacity" && partIds.TryGetValue(curve.Id, out index))
                    ((float*)parts)[index] = curve.Sample((float)effectClock);
            }
        }

        public float LipLevel = -1;
        internal bool OathRing;
        internal PointF? Gaze;
        private unsafe void AimEye(string id,float direction)
        {
            int index;
            if(!parameterIds.TryGetValue(id,out index) || switches.ContainsKey(index) || sequenceParameters.Contains(index) || activeParameter==index) return;
            float min=((float*)Data("ParameterMinimumValues"))[index];
            float max=((float*)Data("ParameterMaximumValues"))[index];
            float target=initial[index]+direction*(direction>0 ? max-initial[index] : initial[index]-min);
            float* value=(float*)parameters+index;
            *value=Math.Max(min,Math.Min(max,*value*.25f+target*.75f));
        }
        public int SpeechStartMs { get { return motion == null ? 0 : motion.SpeechStartMs; } }
        private float appliedTime;

        // Sample only a settled, unmodified idle. Do not advance the clock,
        // switches or physics. Restore the exact frame before rendering.
        internal bool MeasureIdleTargets(List<TouchZone> zones, bool timed, out RectangleF? span)
        {
            span = null;
            if (motion == null || !IsIdle(SelectedLabel) || IsBlending || switches.Count != 0 || sequenceStages.Count != 0 ||
                activeParameter >= 0 || expression.Count != 0 || physicsTime != 0) return false;
            float restore = appliedTime;
            float left = float.MaxValue, top = left, right = float.MinValue, bottom = right;
            try
            {
                // Short-lived targets in timed stages can enter and leave
                // between two normal pose samples.
                int intervals = timed ? 40 : 8;
                for (int i = 0; i <= intervals; i++)
                {
                    Apply(motion.Duration * (i / (float)intervals));
                    foreach (var zone in zones)
                    {
                        var p = zone.Center(this);
                        if (!p.HasValue) continue;
                        left = Math.Min(left, p.Value.X);
                        top = Math.Min(top, p.Value.Y);
                        right = Math.Max(right, p.Value.X);
                        bottom = Math.Max(bottom, p.Value.Y);
                    }
                }
            }
            finally { Apply(restore); }
            if (left <= right) span = RectangleF.FromLTRB(left, top, right, bottom);
            return true;
        }

        public override unsafe void Apply(float time)
        {
            appliedTime = time;
            SampleMotion(time);
            BlendMotionOnly(time);
            Marshal.Copy(motionValues, 0, parameters, initial.Length);
            Marshal.Copy(motionParts, 0, parts, initialParts.Length);
            Opacity = motionOpacity;
            ApplyEffect();
            if (sceneAngle >= 0)
            {
                ((float*)parameters)[sceneAngle] = idleAngle;
                ((float*)parameters)[sceneSwitch] = idleSwitch;
            }
            foreach (var change in expression)
            {
                float* v=(float*)parameters+change.Index;
                if (change.Blend=="Multiply") *v *= change.Value;
                else if (change.Blend=="Overwrite") *v=change.Value;
                else *v += change.Value;
            }
            ApplyListenerValues();
            if (activeParameter >= 0)
            {
                float progress = Math.Min(1, Math.Max(0, time / PressDuration));
                float amount = Ease(Math.Min(progress, 1 - progress) * 3);
                float start = ((float*)parameters)[activeParameter];
                ((float*)parameters)[activeParameter] = start + (destination - start) * amount;
            }
            foreach (var item in switches)
            {
                if (sequenceParameters.Contains(item.Key)) continue;
                var value = item.Value;
                Engine.Write(item.Key, 1, value.Value, long.MaxValue - 1);
                List<int> outputs;
                if (!switchOutputs.TryGetValue(item.Key, out outputs) || value.Rule.Target == 0) continue;
                float progress = value.Value / value.Rule.Target;
                var max = (float*)Data("ParameterMaximumValues");
                foreach (int output in outputs)
                {
                    if (sequenceParameters.Contains(output)) continue;
                    ((float*)parameters)[output] = initial[output] + (max[output] - initial[output]) * progress;
                }
            }
            ApplySequenceStages();
            Engine.Compose((float*)parameters);
            if (Board != null) Board.Apply(this);
            if(Gaze.HasValue && IsIdle(SelectedLabel))
            {
                AimEye("ParamEyeBallX",Gaze.Value.X);
                AimEye("ParamEyeBallY",Gaze.Value.Y);
            }
            int mouth;
            if (LipLevel >= 0 && parameterIds.TryGetValue("ParamMouthOpenY", out mouth))
                ((float*)parameters)[mouth] = LipLevel;
            foreach (var strand in touchStrands) strand.Apply((float*)parameters, switches, activeParameter, physicsTime);
            physicsTime = 0;
            int ring;
            if (parameterIds.TryGetValue("Paramring", out ring) || parameterIds.TryGetValue("ParamRing", out ring))
                ((float*)parameters)[ring] = OathRing ? 1f : 0f;
            update(model);
            for (int i = 0; i < Meshes.Length; i++)
            {
                Mesh mesh = Meshes[i];
                Order[Marshal.ReadInt32(orders, i * 4)] = i;
                // Hidden drawables can retain nonzero opacity and the last pose's vertices.
                // Keep the geometry available for clipping masks and touch areas.
                const byte isVisible = 1;
                bool visible = (((byte*)dynamicFlags)[i] & isVisible) != 0;
                mesh.Alpha = visible ? ((float*)opacities)[i] : 0;
                if (multiplyColors != IntPtr.Zero && visible)
                {
                    float* color = (float*)multiplyColors + 4 * i;
                    mesh.Red = color[0];
                    mesh.Green = color[1];
                    mesh.Blue = color[2];
                }
                mesh.HitMeasured = false;
                if (mesh.Points.Length > 0) Marshal.Copy(mesh.Positions, mesh.Points, 0, mesh.Points.Length);
            }
            resetFlags(model);
        }

        public override void Dispose()
        {
            stopIndex = true;
            if (modelBuffer != IntPtr.Zero) Marshal.FreeHGlobal(modelBuffer);
            if (mocBuffer != IntPtr.Zero) Marshal.FreeHGlobal(mocBuffer);
            if (dll != IntPtr.Zero) FreeLibrary(dll);
            modelBuffer = mocBuffer = dll = IntPtr.Zero;
        }
    }

    internal sealed class Motion
    {
        public readonly List<Curve> Curves = new List<Curve>();
        public readonly float Duration;
        public readonly bool HasMouth;
        public readonly int SpeechStartMs;
        public readonly float? FadeInTime, FadeOutTime;
        public readonly bool HasFinishEvent;
        internal static float? Fade(Dictionary<string,object> item, string key)
        {
            object value;
            if (!item.TryGetValue(key, out value) || value == null) return null;
            float seconds = Convert.ToSingle(value);
            return seconds >= 0 && !float.IsInfinity(seconds) ? (float?)seconds : null;
        }

        public Motion(string path)
        {
            var data = CubismModel.Json(path);
            var meta = (Dictionary<string, object>)data["Meta"];
            FadeInTime = Fade(meta, "FadeInTime");
            FadeOutTime = Fade(meta, "FadeOutTime");
            Duration = Convert.ToSingle(meta["Duration"]);
            if (!(Duration > 0) || float.IsInfinity(Duration)) throw new InvalidDataException("动作时长无效。");
            object events;
            if (data.TryGetValue("UserData", out events) && events is IList)
            {
                // Some exports preserve only time markers: optional setup, speech start, end.
                var list = (IList)events;
                foreach (var ev in list.OfType<Dictionary<string,object>>())
                    if (ev.ContainsKey("Value") && Convert.ToString(ev["Value"]).Contains("OnFinishAnim")) HasFinishEvent = true;
                if (list.Count >= 2)
                {
                    var start = list[list.Count - 2] as Dictionary<string, object>;
                    object value;
                    float seconds;
                    if (start != null && start.TryGetValue("Time", out value) &&
                        float.TryParse(Convert.ToString(value), out seconds) && seconds > 0 && seconds < Duration * .65f)
                        SpeechStartMs = (int)Math.Round(seconds * 1000);
                }
            }
            foreach (Dictionary<string, object> entry in (IList)data["Curves"])
            {
                var values = (IList)entry["Segments"];
                if (values.Count < 2) continue;
                float[] points = new float[values.Count];
                for (int i = 0; i < points.Length; i++) points[i] = Convert.ToSingle(values[i]);
                if ((string)entry["Id"] == "ParamMouthOpenY") HasMouth = true;
                Curves.Add(new Curve((string)entry["Target"], (string)entry["Id"], points) { FadeInTime = Fade(entry, "FadeInTime") });
            }
        }

        internal sealed class Curve
        {
            public readonly string Target, Id;
            public float? FadeInTime;
            private readonly float[] points;
            private readonly int[] starts;

            public Curve(string target, string id, float[] values)
            {
                Target = target;
                Id = id;
                points = values;
                var segments = new List<int>();
                int pos = 0;
                while (pos + 2 < values.Length)
                {
                    segments.Add(pos);
                    int kind = (int)values[pos + 2];
                    pos += kind == 1 ? 7 : 3;
                    if (kind < 0 || kind > 3 || pos + 1 >= values.Length)
                        throw new InvalidDataException("动作曲线格式无效。");
                }
                starts = segments.ToArray();
            }

            private static float Bezier(float a, float b, float c, float d, float t)
            {
                float r = 1 - t;
                return r * r * r * a + 3 * t * r * (r * b + t * c) + t * t * t * d;
            }

            public bool IsConstant(float value)
            {
                foreach (int i in starts)
                {
                    int end = i + ((int)points[i + 2] == 1 ? 7 : 3);
                    if (Math.Abs(points[end + 1] - value) > .001f) return false;
                }
                return true;
            }

            public float Sample(float time)
            {
                if (time <= points[0]) return points[1];
                int lo = 0, hi = starts.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi) / 2;
                    if (points[starts[mid]] <= time) lo = mid + 1;
                    else hi = mid;
                }
                if (lo == 0) return points[1];
                int k = starts[lo - 1];
                int kind = (int)points[k + 2];
                int end = k + (kind == 1 ? 7 : 3);
                if (time >= points[end]) return points[end + 1];
                if (kind == 2) return points[k + 1];
                if (kind == 3) return points[end + 1];
                if (kind == 0)
                {
                    float fraction = (time - points[k]) / (points[end] - points[k]);
                    return points[k + 1] + (points[end + 1] - points[k + 1]) * fraction;
                }
                float left = 0, right = 1;
                for (int i = 0; i < 12; i++)
                {
                    float mid = (left + right) / 2;
                    if (Bezier(points[k], points[k + 3], points[k + 5], points[end], mid) < time) left = mid;
                    else right = mid;
                }
                return Bezier(points[k + 1], points[k + 4], points[k + 6], points[end + 1], (left + right) / 2);
            }
        }
    }
}
