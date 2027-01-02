using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace AzurLaneL2D
{
    internal sealed class BundleFile
    {
        public string Category;
        public string Name;
        public string Stem;
        public long Bytes;
        public string Relative { get { return Category + "/" + Name; } }
    }

    internal sealed class SkinChoice
    {
        public ModelInfo Model;
        public string OtherForm;
        internal bool IsDual { get { return Model != null ? Model.IsDual : Type == SkinPairs.Label || OtherForm != null; } }
        internal string CardType { get { return IsDual ? SkinPairs.Label : Type == "Spine" ? "动态立绘" : Type; } }
        internal string FormNames { get { return OtherForm == null ? Key : SkinPairs.Name(Key, OtherForm); } }

        internal bool HasOneForm(ModelInfo model)
        {
            if (model.IsDual) return false;
            var eq = StringComparer.OrdinalIgnoreCase;
            if (OtherForm != null)
                return model.Kind == "spine" && (eq.Equals(model.AssetName, Key) || eq.Equals(model.AssetName, OtherForm));
            int split = Key.IndexOf(" / ", StringComparison.Ordinal);
            return split > 0 && ((model.Kind == "live2d" && eq.Equals(model.AssetName, Key.Substring(0, split))) ||
                (model.Kind == "spine" && eq.Equals(model.AssetName, Key.Substring(split + 3))));
        }

        public string State;
        public bool Star;
        public string Key;
        public string Display;
        internal string SearchAliases;
        public string Type;
        public List<BundleFile> Files;
        public long Size { get { return Model != null ? Model.TotalBytes : Files.Sum(f => f.Bytes); } }

        public static SkinChoice Pair(SkinChoice live, SkinChoice spine)
        {
            return new SkinChoice
            {
                Key = SkinPairs.Name(live.Key, spine.Key),
                SearchAliases = live.SearchAliases + " " + spine.SearchAliases,
                Display = SkinPairs.Title(live.Key) ?? (string.IsNullOrEmpty(live.Display) ? spine.Display : live.Display),
                Type = SkinPairs.Label,
                Files = live.Files.Union(spine.Files).ToList()
            };
        }

        // The first item is the default extraction. Never union the files of
        // alternatives: selecting a skin must not also export its static copies.
        internal List<SkinChoice> Alternatives;
        internal IEnumerable<SkinChoice> Versions()
        {
            yield return this;
            if (Alternatives != null)
                foreach (var choice in Alternatives) yield return choice;
        }

        private static readonly Regex Variant = new Regex(@"(?:_n|_hx|_shophx)+$", RegexOptions.IgnoreCase);
        internal static string BaseKey(string key) { return Variant.Replace(key, ""); }

        private int Priority()
        {
            int rank = IsDual ? 0 : Type == "Live2D" ? 1 : Type == "Spine" ? 2 : 3;
            string suffix = Variant.Match(Key).Value;
            return rank * 10 + (suffix.Length == 0 ? 0 : suffix.Equals("_hx",StringComparison.OrdinalIgnoreCase) ? 1 :
                suffix.Equals("_n",StringComparison.OrdinalIgnoreCase) ? 2 : 3);
        }

        internal static List<SkinChoice> Preferred(List<SkinChoice> items)
        {
            var comparer = StringComparer.OrdinalIgnoreCase;
            var links = new Dictionary<string,string>(comparer);
            foreach (var item in items)
            {
                if (item.OtherForm != null) links[BaseKey(item.OtherForm)] = BaseKey(item.Key);
                if (item.Type == SkinPairs.Label)
                {
                    var parts = item.Key.Split(new[] { " / " }, StringSplitOptions.None);
                    if (parts.Length == 2) links[BaseKey(parts[1])] = BaseKey(parts[0]);
                }
            }
            var groups = items.GroupBy(item => {
                string key = BaseKey(item.Key.Split(' ')[0]);
                string first;
                return links.TryGetValue(key, out first) ? first : key;
            }, comparer);
            var result = new List<SkinChoice>();
            foreach (var group in groups)
            {
                var ordered = group.OrderBy(c => c.Priority()).ThenBy(c => c.Key, comparer)
                    .ThenBy(c => c.Files[0].Category, comparer).ToList();
                var main = ordered[0];
                if (ordered.Count > 1) main.Alternatives = ordered.Skip(1).ToList();
                result.Add(main);
            }
            return result.OrderBy(c => c.Key, comparer).ToList();
        }

        public bool Matches(string kind, string query)
        {
            if(kind=="动态立绘") kind="Spine";
            if (kind == SkinPairs.Label ? !IsDual :
                !Type.StartsWith(kind, StringComparison.Ordinal) &&
                !(Type == SkinPairs.Label && (kind == "Live2D" || kind == "Spine"))) return false;
            string text = Key + " " + Display + " " + OtherForm + " " + SearchAliases;
            if (IsDual) text += " " + (Key + " " + OtherForm).Replace("_", "");
            return AppUtil.MatchesSkin(query, Type, text, IsDual);
        }
    }

    internal sealed class SkinSource
    {
        private static readonly string[] Folders = { "painting", "paintings", "paintingface", "spinepainting", "live2d", "l2d" };
        private static readonly Regex SafeName = new Regex(@"^[a-zA-Z0-9_][a-zA-Z0-9_.-]*$", RegexOptions.Compiled);
        private static readonly Regex BundleExt = new Regex(@"\.(ys|ab|bundle|unity3d)$", RegexOptions.IgnoreCase);
        private readonly Dictionary<string, BundleFile> index = new Dictionary<string, BundleFile>(StringComparer.OrdinalIgnoreCase);
        public string Root;
        public string Serial;
        public string Adb;
        public bool Remote { get { return !string.IsNullOrEmpty(Serial); } }
        public override string ToString()
        {
            if (Remote) return "安卓  " + Serial + "   " + Root;
            string paths = string.Join("、", Folders.Where(name => Directory.Exists(Path.Combine(Root, name))));
            return "本机  " + Root + "   [" + paths + "]";
        }

        internal static bool ValidName(string name)
        {
            if (!SafeName.IsMatch(name) || name.EndsWith(".")) return false;
            string ext = Path.GetExtension(name);
            return (ext == "" || BundleExt.IsMatch(name) || ext.Equals(".asset_res", StringComparison.OrdinalIgnoreCase)) &&
                   !Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase);
        }

        private void Add(string category, string name, long size)
        {
            if (size <= 0 || !ValidName(name) || !Folders.Contains(category)) return;
            string stem = BundleExt.Replace(name, "");
            string key = category + "/" + stem;
            if (index.ContainsKey(key) && name != stem) return;
            index[key] = new BundleFile { Category = category, Name = name, Stem = stem, Bytes = size };
        }

        private void Include(List<BundleFile> files, string category, string stem)
        {
            BundleFile file;
            if (index.TryGetValue(category + "/" + stem, out file) && !files.Contains(file)) files.Add(file);
        }

        private readonly Dictionary<string,string[]> manifest = new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
        internal bool HasManifest { get { return manifest.Count != 0; } }

        private void ReadManifest(CancellationToken token)
        {
            manifest.Clear();
            string helper = Path.Combine(Path.GetDirectoryName(AppPaths.PaintingHelperPath), "skin_cards.py");
            if (!File.Exists(helper) || !File.Exists(AppPaths.PaintingRuntimePath)) return;
            if (!Remote && !new[] { "", ".ys", ".ab", ".bundle", ".unity3d" }
                .Any(ext => File.Exists(Path.Combine(Root, "dependencies" + ext)))) return;
            var args = new List<string> { "-B", "-X", "utf8", helper, "--dependencies", Root };
            if (Remote) { args.Add(Adb); args.Add(Serial); }
            try
            {
                string output = AndroidBridge.Exec(AppPaths.PaintingRuntimePath, token, 20000, args.ToArray());
                foreach (string line in output.Split('\n'))
                {
                    var row = line.TrimEnd('\r').Split('\t');
                    if (row[0].StartsWith("painting/") || row[0].StartsWith("spinepainting/"))
                        manifest[row[0]] = row.Skip(1).ToArray();
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Debug.WriteLine("Skin dependency list unavailable: " + ex.Message); }
        }

        private void CheckLooseSpine(List<SkinChoice> items, CancellationToken token)
        {
            if (Remote) return;
            string helper = Path.Combine(Path.GetDirectoryName(AppPaths.PaintingHelperPath), "skin_cards.py");
            if (!File.Exists(helper) || !File.Exists(AppPaths.PaintingRuntimePath)) return;
            var singles = items.Where(c => c.Type == "Spine" && c.Files.Count == 1 &&
                !manifest.ContainsKey("spinepainting/" + c.Files[0].Stem)).ToList();
            for (int i = 0; i < singles.Count; i += 64)
            {
                var args = new List<string> { "-B", "-X", "utf8", helper, "--check-spine", Root };
                args.AddRange(singles.Skip(i).Take(64).Select(c => c.Files[0].Name));
                try
                {
                    string output = AndroidBridge.Exec(AppPaths.PaintingRuntimePath, token, 20000, args.ToArray());
                    var invalid = new HashSet<string>(output.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries),
                        StringComparer.OrdinalIgnoreCase);
                    items.RemoveAll(c => c.Type == "Spine" && c.Files.Count == 1 && invalid.Contains(c.Files[0].Name));
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { Debug.WriteLine("Spine metadata unavailable: " + ex.Message); return; }
            }
        }

        private void IncludeFace(List<BundleFile> files, string stem)
        {
            while (!files.Any(f => f.Category == "paintingface"))
            {
                Include(files, "paintingface", stem);
                int split = stem.LastIndexOf('_');
                if (split < 1) break;
                stem = stem.Substring(0, split);
            }
        }

        private List<BundleFile> Dependencies(BundleFile main)
        {
            var files = new List<BundleFile> { main };
            string[] required;
            bool known = manifest.TryGetValue(main.Category + "/" + main.Stem, out required);
            if (main.Category == "spinepainting")
            {
                string key = SpineKey(main.Stem);
                // A skeleton subasset or a loose effect is not a second skin.
                if (main.Stem.EndsWith("_skeletondata.asset_res", StringComparison.OrdinalIgnoreCase)) return null;
                if (known && main.Stem != key && !manifest.ContainsKey("painting/" + key) &&
                    !manifest.ContainsKey("spinepainting/" + key)) return null;
                Include(files, main.Category, key + "_tex");
                Include(files, main.Category, key + "_atlas");
                Include(files, main.Category, key + "_res");
                Include(files, main.Category, key + "_skeletondata.asset_res");
                if (key.EndsWith("_hx", StringComparison.OrdinalIgnoreCase) &&
                    !index.ContainsKey(main.Category + "/" + key + "_res"))
                    Include(files, main.Category, key.Substring(0, key.Length - 3) + "_res");
                // The Spine exporter loads matching bundles only. A prefab that
                // just references another skin's skeleton is not a separate model.
                if (known && required.Length > 0 && !files.Any(f =>
                    required.Contains(f.Category + "/" + f.Stem, StringComparer.OrdinalIgnoreCase))) return null;
                return files;
            }
            if (main.Category != "painting") return files;
            if (known)
            {
                foreach (string path in required)
                {
                    BundleFile dependency;
                    if (index.TryGetValue(path, out dependency))
                    {
                        if (!files.Contains(dependency)) files.Add(dependency);
                    }
                    else if (!path.StartsWith("paintingface/")) return null;
                }
            }
            else
            {
                // Loose copies can lack a manifest. Keep numbered skins separate
                // and look for layers only under the exact stem / variant base.
                Include(files, "painting", "touming_tex");
                string stem = main.Stem;
                string basis = SkinChoice.BaseKey(stem);
                foreach (string name in new[] { stem, basis }.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    Include(files, "paintings", name);
                    foreach (string folder in new[] { "painting", "paintings" })
                    {
                        Include(files, folder, name + "_tex");
                        Include(files, folder, name + "_rw_tex");
                        Include(files, folder, name + "_bj_tex");
                        for (int i = 0; i <= 4; i++)
                        {
                            Include(files, folder, name + "_bj" + i + "_tex");
                            Include(files, folder, name + "_rw" + i + "_tex");
                        }
                    }
                    if (files.Any(f => f.Stem.Equals(name + "_tex", StringComparison.OrdinalIgnoreCase))) break;
                }
            }
            // The painting reader only searches texture names starting with
            // the prefab's first segment. Exclude aliases it cannot reconstruct.
            string prefix = main.Stem.Split('_')[0];
            if (!files.Any(f => (f.Category == "paintings" || (f.Category == "painting" &&
                f.Stem.EndsWith("_tex", StringComparison.OrdinalIgnoreCase))) &&
                f.Stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                !f.Stem.Equals("touming_tex", StringComparison.OrdinalIgnoreCase))) return null;
            IncludeFace(files, main.Stem);
            return files;
        }

        private static string SpineKey(string stem)
        {
            return Regex.Replace(stem, @"(?:_skeletondata\.asset)?_res$", "", RegexOptions.IgnoreCase);
        }

        public List<SkinChoice> Read(NameMapping names, CancellationToken token)
        {
            index.Clear();
            if (Remote)
            {
                string listing = AndroidBridge.Read(Adb, Serial, Root, token);
                foreach (string line in listing.Split('\n'))
                {
                    var match = Regex.Match(line.Trim(), @"^(\d+)\s+(?:\./)?([a-z0-9]+)/([^/]+)$");
                    long size;
                    if (match.Success && long.TryParse(match.Groups[1].Value, out size))
                        Add(match.Groups[2].Value, match.Groups[3].Value, size);
                }
            }
            else
            {
                foreach (string folder in Folders)
                {
                    string path = Path.Combine(Root, folder);
                    if (!Directory.Exists(path)) continue;
                    foreach (FileInfo info in new DirectoryInfo(path).EnumerateFiles())
                    {
                        token.ThrowIfCancellationRequested();
                        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || !ValidName(info.Name)) continue;
                        if (!IsBundle(info.FullName)) continue;
                        Add(folder, info.Name, info.Length);
                    }
                }
            }
            ReadManifest(token);
            var results = new List<SkinChoice>();
            foreach (var main in index.Values)
            {
                token.ThrowIfCancellationRequested();
                if (main.Category == "paintingface" || main.Category == "paintings" ||
                    main.Stem.EndsWith("_tex", StringComparison.OrdinalIgnoreCase) ||
                    main.Stem.EndsWith("_atlas", StringComparison.OrdinalIgnoreCase)) continue;
                string key = main.Category == "spinepainting" ? SpineKey(main.Stem) : main.Stem;
                if (AppUtil.HiddenSkin(key)) continue;
                if (key != main.Stem && index.ContainsKey(main.Category + "/" + key)) continue;
                bool approx;
                string rawName = names.LookupRaw(key, out approx);
                string display = NameMapping.CleanDisplayName(rawName);
                var files = Dependencies(main);
                if (files == null) continue;
                string type = main.Category == "painting" ? "静态立绘" :
                    main.Category == "spinepainting" ? "Spine" : "Live2D";
                if (files.Any(f => f.Category == "paintingface")) type += " + 表情";
                results.Add(new SkinChoice { Key = key, SearchAliases = rawName, Display = display == null ? "" : display + (approx ? "（近似）" : ""),
                                             Type = type, Files = files });
            }
            CheckLooseSpine(results, token);
            var pairs=SkinPairs.Load(AppConfig.Load().GalleryData);
            pairs.MergeLive(results, results.Where(c => c.Type == "Live2D"), results.Where(c => c.Type == "Spine"),
                c => c.Key, SkinChoice.Pair);
            pairs.MergeSpine(results,results.Where(c=>c.Type=="Spine"),c=>c.Key,
                (c,title)=>c.Display=title, (first,second)=>new SkinChoice {
                    Key=first.Key, OtherForm=second.Key, Display=first.Display, Type=first.Type,
                    SearchAliases=first.SearchAliases+" "+second.SearchAliases,
                    Files=first.Files.Union(second.Files).ToList()
                });
            return SkinChoice.Preferred(results);
        }

        private static bool IsBundle(string path)
        {
            try
            {
                using (var source = File.OpenRead(path))
                {
                    byte[] head = new byte[5];
                    return source.Read(head, 0, head.Length) == 5 && Encoding.ASCII.GetString(head) == "Unity";
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static bool HasSkins(string root, CancellationToken token)
        {
            foreach (string folder in new[] { "painting", "spinepainting", "live2d", "l2d" })
            {
                string path = Path.Combine(root, folder);
                if (!Directory.Exists(path)) continue;
                try
                {
                    foreach (string f in Directory.EnumerateFiles(path))
                    {
                        token.ThrowIfCancellationRequested();
                        if (ValidName(Path.GetFileName(f)) && IsBundle(f)) return true;
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return false;
        }

        public static List<SkinSource> Local(string input, string selected, CancellationToken token)
        {
            var roots = new List<SkinSource>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<Tuple<string, int>>();
            if (selected != null) queue.Enqueue(Tuple.Create(selected, 8));
            else
            {
                string hint = File.Exists(input) ? Path.GetDirectoryName(input) : input;
                if (Directory.Exists(hint)) queue.Enqueue(Tuple.Create(hint, 4));
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                foreach (string dir in new[] { AppPaths.BaseDir, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Path.Combine(profile, "Downloads"),
                    Path.Combine(profile, "Documents", "MuMuSharedFolder") })
                    queue.Enqueue(Tuple.Create(dir, 3));
                foreach (var drive in DriveInfo.GetDrives())
                    if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                        queue.Enqueue(Tuple.Create(drive.RootDirectory.FullName, 2));
            }
            var skip = new HashSet<string>(new[] { "Windows", "AppData", "System Volume Information", "ProgramData",
                "Program Files", "Program Files (x86)", "node_modules", "Codex", "Live2DOutput", "SpineOutput",
                "PaintingOutput", "RawSkinAssets", "tools", "Recovery" }, StringComparer.OrdinalIgnoreCase);
            while (queue.Count != 0)
            {
                token.ThrowIfCancellationRequested();
                var entry = queue.Dequeue();
                if (string.IsNullOrEmpty(entry.Item1) || !Directory.Exists(entry.Item1)) continue;
                var dir = new DirectoryInfo(entry.Item1);
                if (Folders.Contains(dir.Name.ToLowerInvariant()) && dir.Parent != null) dir = dir.Parent;
                if (!seen.Add(dir.FullName)) continue;
                try
                {
                    if (HasSkins(dir.FullName, token))
                    {
                        roots.Add(new SkinSource { Root = dir.FullName });
                        if (dir.Name.Equals("AssetBundles", StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    if (entry.Item2 == 0) continue;
                    foreach (var child in dir.EnumerateDirectories())
                    {
                        token.ThrowIfCancellationRequested();
                        if ((child.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System)) != 0 ||
                            (selected == null && skip.Contains(child.Name)) || Folders.Contains(child.Name.ToLowerInvariant())) continue;
                        queue.Enqueue(Tuple.Create(child.FullName, entry.Item2 - 1));
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return roots;
        }
    }

    internal static class AndroidBridge
    {
        private static volatile string lastDiagnosticLog = "";
        internal static string LastDiagnosticLog
        {
            get { return lastDiagnosticLog; }
            private set { lastDiagnosticLog = value; }
        }

        private static void TraceLine(StringBuilder trace, string text)
        {
            trace.Append('[').Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append("] ").AppendLine(text);
        }

        private static void AppendDaemonLog(StringBuilder trace, string temp)
        {
            try
            {
                string path = Path.Combine(temp, "adb.log");
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    // Bound the read even if a long-running daemon has a very large log.
                    file.Position = Math.Max(0, file.Length - 65536);
                    using (var reader = new StreamReader(file))
                    {
                        var tail = new Queue<string>();
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            if (tail.Count == 15) tail.Dequeue();
                            tail.Enqueue(line);
                        }
                        TraceLine(trace, path + " (last " + tail.Count + " lines)");
                        foreach (string entry in tail) trace.AppendLine(entry);
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
        }

        private static bool ValidHome(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !Directory.Exists(value) || !Path.IsPathRooted(value) ||
                Path.GetPathRoot(value).Length < 3) return false;
            string full = Path.GetFullPath(value);
            return full.TrimEnd('\\','/') != Path.GetPathRoot(full).TrimEnd('\\','/');
        }

        // GUI launchers can pass a missing or drive-relative home. Keep any valid
        // custom home and repair only the child environment, never Windows settings.
        internal static void PrepareAdbEnvironment(ProcessStartInfo info)
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (string key in new[] { "TEMP", "TMP" })
                if (!Directory.Exists(info.EnvironmentVariables[key]))
                    info.EnvironmentVariables[key] = Path.GetTempPath();
            if (!ValidHome(profile)) profile = Environment.GetEnvironmentVariable("USERPROFILE");
            if (!ValidHome(profile)) return;
            foreach (string key in new[] { "USERPROFILE", "HOME", "ANDROID_SDK_HOME", "ANDROID_USER_HOME" })
            {
                string value = info.EnvironmentVariables[key];
                if (key == "ANDROID_SDK_HOME" && string.IsNullOrEmpty(value)) continue;
                if (!ValidHome(value))
                    info.EnvironmentVariables[key] = key == "ANDROID_USER_HOME" ? Path.Combine(profile, ".android") : profile;
            }
        }

        internal static string Exec(string exe, CancellationToken token, int timeout, params string[] args)
        {
            return RunCommand(null, exe, token, timeout, args);
        }

        private static string RunCommand(StringBuilder trace, string exe, CancellationToken token, int timeout, params string[] args)
        {
            token.ThrowIfCancellationRequested();
            if (trace != null)
                TraceLine(trace, Path.GetFileNameWithoutExtension(exe) + " " + string.Join(" ", args));
            var info = new ProcessStartInfo(exe, string.Join(" ", args.Select(Extractor.QuoteArg)))
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe),
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            bool android = string.Equals(Path.GetFileName(exe), "adb.exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFileName(exe), "MuMuManager.exe", StringComparison.OrdinalIgnoreCase);
            if (android || (args.Length >= 7 && args[4] == "--dependencies")) PrepareAdbEnvironment(info);
            // A WinForms process may have no standard input handle at cold start.
            info.RedirectStandardInput = android;
            using (var process = new Process { StartInfo = info })
            {
                try { process.Start(); }
                catch (Exception ex)
                {
                    if (trace != null) TraceLine(trace, ex.Message);
                    throw;
                }
                if (android) process.StandardInput.Close();
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                var clock = Stopwatch.StartNew();
                bool stopped = false;
                while (!process.WaitForExit(100))
                {
                    if (!token.IsCancellationRequested && clock.ElapsedMilliseconds < timeout) continue;
                    try { process.Kill(); process.WaitForExit(1500); } catch (InvalidOperationException) { }
                    stopped = true;
                    break;
                }
                bool complete = Task.WaitAll(new Task[] { output, error }, 3000);
                if (trace != null)
                {
                    string status = process.HasExited ? process.ExitCode.ToString() : "unknown";
                    trace.Append("exit=").Append(status).Append(stopped ? " (interrupted)" : "");
                    string stdout = output.Status == TaskStatus.RanToCompletion ? output.Result : "(incomplete)";
                    string stderr = error.Status == TaskStatus.RanToCompletion ? error.Result : "(incomplete)";
                    if (stdout.Length == 0) trace.Append("   stdout: (empty)");
                    if (stderr.Length == 0) trace.Append("   stderr: (empty)");
                    trace.AppendLine();
                    if (stdout.Length != 0) AppendStream(trace, "stdout", stdout);
                    if (stderr.Length != 0) AppendStream(trace, "stderr", stderr);
                }
                if (stopped)
                {
                    token.ThrowIfCancellationRequested();
                    throw new TimeoutException("连接或读取超时，请检查设备。");
                }
                if (!complete)
                    throw new IOException("设备命令未正常结束。");
                bool daemonFailed = android && (error.Result.IndexOf("failed to start daemon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    output.Result.IndexOf("failed to start daemon", StringComparison.OrdinalIgnoreCase) >= 0);
                if (process.ExitCode != 0 || daemonFailed)
                {
                    string detail = (error.Result + " " + output.Result).Trim();
                    if (android && detail.IndexOf("Cannot mkdir", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        detail.IndexOf(".android", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new IOException("ADB 无法创建 .android 目录，请检查 Windows 用户目录的写入权限。 原始日志：" + AppUtil.Shorten(detail, 200));
                    if (daemonFailed)
                        throw new IOException("请检查 Windows 用户目录权限和 ADB 服务端口是否被占用。 原始日志：" + AppUtil.Shorten(detail, 260));
                    throw new IOException(detail.Length == 0 ? "exit=" + process.ExitCode : AppUtil.Shorten(detail, 180));
                }
                return output.Result;
            }
        }

        private static void AppendStream(StringBuilder trace, string name, string raw)
        {
            trace.Append(name).Append(": ").Append(raw);
            if (raw[raw.Length - 1] != '\n') trace.AppendLine();
        }

        private const int MuMuStartWait = 12000;
        private const int AdbConnectWait = 8000;

        private sealed class MuMuState
        {
            public bool ManagerFound;
            public bool AnyProcess;
            public bool AnyAndroidStarted;
            public bool Starting;
            public string Manager;
            public readonly List<string> Ports = new List<string>();
            public readonly Dictionary<int,string> Instances = new Dictionary<int,string>();
        }

        private sealed class AdbDeviceList
        {
            public readonly List<string> Online = new List<string>();
            public readonly List<string> Offline = new List<string>();
            public readonly List<string> Unauthorized = new List<string>();
        }

        private static bool Flag(Dictionary<string, object> info, string key)
        {
            object value;
            if (!info.TryGetValue(key, out value) || value == null) return false;
            if (value is bool) return (bool)value;
            string text = Convert.ToString(value);
            return string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) || text == "1";
        }

        private static void AddMuMuCandidates(List<string> candidates, string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            try
            {
                candidates.Add(Path.Combine(root, "nx_main", "adb.exe"));
                candidates.Add(Path.Combine(root, "shell", "adb.exe"));
                string device = Path.Combine(root, "nx_device");
                if (Directory.Exists(device))
                {
                    foreach (string version in Directory.GetDirectories(device))
                        candidates.Add(Path.Combine(version, "shell", "adb.exe"));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static List<string> MuMuCandidates()
        {
            var candidates = new List<string>();
            // MuMu has used several install layouts and uninstall key names.
            try
            {
                foreach (RegistryKey hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
                {
                    foreach (string prefix in new[] { @"SOFTWARE\", @"SOFTWARE\WOW6432Node\" })
                    {
                        using (RegistryKey uninstall = hive.OpenSubKey(prefix + @"Microsoft\Windows\CurrentVersion\Uninstall"))
                        {
                            if (uninstall == null) continue;
                            foreach (string name in uninstall.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey key = uninstall.OpenSubKey(name))
                                    {
                                        if (key == null) continue;
                                        string display = key.GetValue("DisplayName") as string;
                                        string root = key.GetValue("InstallLocation") as string;
                                        bool isMuMu = (!string.IsNullOrEmpty(display) &&
                                                       display.IndexOf("MuMu", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                                      (!string.IsNullOrEmpty(root) &&
                                                       root.IndexOf("MuMu", StringComparison.OrdinalIgnoreCase) >= 0);
                                        if (isMuMu) AddMuMuCandidates(candidates, root);
                                    }
                                }
                                catch (Exception) { }
                            }
                        }
                    }
                }
            }
            catch (Exception) { }
            // Also inspect running MuMu executables, which works even if the
            // uninstall entry is missing or uses a new registry layout.
            try
            {
                foreach (Process process in Process.GetProcesses())
                {
                    try
                    {
                        if (!new[] { "MuMuNxDevice", "MuMuNxMain", "MuMuPlayer", "MuMuManager", "NemuPlayer" }
                            .Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase)) continue;
                        string file = process.MainModule == null ? null : process.MainModule.FileName;
                        string dir = string.IsNullOrEmpty(file) ? null : Path.GetDirectoryName(file);
                        for (int depth = 0; depth < 4 && !string.IsNullOrEmpty(dir); depth++)
                        {
                            if (depth == 0) candidates.Add(Path.Combine(dir, "adb.exe"));
                            AddMuMuCandidates(candidates, dir);
                            dir = Path.GetDirectoryName(dir);
                        }
                    }
                    catch (Exception) { }
                    finally { process.Dispose(); }
                }
            }
            catch (Exception) { }
            foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
                foreach (string name in new[] { @"Netease\MuMuPlayer", @"Netease\MuMuPlayer-12.0", @"Netease\MuMu", "MuMuPlayer" })
                    AddMuMuCandidates(candidates, Path.Combine(root, name));
            return candidates;
        }

        private static string LocateAdb()
        {
            var candidates = MuMuCandidates();
            candidates.Add(Path.Combine(AppPaths.BaseDir, "tools", "platform-tools", "adb.exe"));
            string sdkRoot = Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
            if (!string.IsNullOrEmpty(sdkRoot)) candidates.Add(Path.Combine(sdkRoot, "platform-tools", "adb.exe"));
            string androidHome = Environment.GetEnvironmentVariable("ANDROID_HOME");
            if (!string.IsNullOrEmpty(androidHome)) candidates.Add(Path.Combine(androidHome, "platform-tools", "adb.exe"));
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Android", "Sdk", "platform-tools", "adb.exe"));
            foreach (string item in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                string dir = item.Trim().Trim('"');
                if (Directory.Exists(dir) && Path.IsPathRooted(dir)) candidates.Add(Path.Combine(dir, "adb.exe"));
            }
            var available = candidates.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists).ToList();
            return available.FirstOrDefault(p => File.Exists(ManagerBeside(p))) ?? available.FirstOrDefault();
        }

        private static string ManagerBeside(string adb)
        {
            return Path.Combine(Path.GetDirectoryName(adb), "MuMuManager.exe");
        }

        private static string LocalManager(string adb)
        {
            string manager = ManagerBeside(adb);
            if (File.Exists(manager)) return manager;
            DirectoryInfo dir = Directory.GetParent(adb);
            for (int i = 0; i < 5 && dir != null && dir.Parent != null; ++i, dir = dir.Parent)
                foreach (string folder in new[] { "nx_main", "shell" })
                {
                    string file = Path.Combine(dir.FullName, folder, "MuMuManager.exe");
                    if (File.Exists(file)) return file;
                }
            return null;
        }

        private static string LocateMuMuManager(string adb)
        {
            return LocalManager(adb) ?? MuMuCandidates().Select(ManagerBeside)
                .Distinct(StringComparer.OrdinalIgnoreCase).FirstOrDefault(File.Exists);
        }

        [DllImport("iphlpapi.dll")]
        private static extern uint GetExtendedTcpTable(IntPtr table, ref int bytes, bool sort,
            int family, int tableClass, int reserved);

        private static int[] DiscoverMuMuListeningPorts()
        {
            var owners = new HashSet<int>();
            foreach (string name in new[] { "MuMuNxDevice", "MuMuPlayer", "MuMuVMMHeadless", "NemuHeadless", "NemuPlayer" })
                foreach (Process process in Process.GetProcessesByName(name))
                    using (process) owners.Add(process.Id);
            var ports = new HashSet<int>();
            int bytes = 0;
            const int ipv4 = 2, listeners = 3;
            if (owners.Count == 0 || GetExtendedTcpTable(IntPtr.Zero, ref bytes, false, ipv4, listeners, 0) != 122)
                return new int[0];
            for (int attempt = 0; attempt < 3; attempt++)
            {
                IntPtr buffer = Marshal.AllocHGlobal(bytes);
                try
                {
                    uint code = GetExtendedTcpTable(buffer, ref bytes, false, ipv4, listeners, 0);
                    if (code == 122) continue; // Table grew between calls.
                    if (code != 0) break;
                    // MIB_TCPROW_OWNER_PID consists of six DWORDs. Port is network byte order.
                    int count = Marshal.ReadInt32(buffer);
                    for (int i = 0; i < count; i++)
                    {
                        int row = 4 + 24 * i;
                        if (!owners.Contains(Marshal.ReadInt32(buffer, row + 20))) continue;
                        int port = Marshal.ReadByte(buffer, row + 8) * 256 + Marshal.ReadByte(buffer, row + 9);
                        if ((port >= 16384 && port <= 16999) || port == 7555 || port == 5555) ports.Add(port);
                    }
                    break;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            return ports.OrderBy(p => p >= 16384 ? p : p == 7555 ? 17000 : 17001).ToArray();
        }

        private static MuMuState ReadMuMu(string manager, CancellationToken token, StringBuilder trace)
        {
            var state = new MuMuState { Manager = manager };
            if (manager == null) return state;
            state.ManagerFound = true;
            string json = RunCommand(trace, manager, token, 15000, "info", "-v", "all");
            var instances = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            if (instances == null) return state;
            if (instances.ContainsKey("adb_port") || instances.ContainsKey("player_state") ||
                instances.ContainsKey("is_android_started"))
                instances = new Dictionary<string, object> { { "0", instances } };
            foreach (var entry in instances)
            {
                var info = entry.Value as Dictionary<string, object>;
                if (info == null) continue;
                bool process = Flag(info, "is_process_started");
                object field;
                bool started = Flag(info, "is_android_started") || (info.TryGetValue("player_state", out field) &&
                    string.Equals(Convert.ToString(field), "start_finished", StringComparison.OrdinalIgnoreCase));
                if (process || started) state.AnyProcess = true;
                if (started)
                {
                    state.AnyAndroidStarted = true;
                    int port;
                    string host = info.TryGetValue("adb_host_ip", out field) ? Convert.ToString(field).Trim() : "";
                    if (host.Length == 0) host = "127.0.0.1";
                    string serial = null;
                    if (info.TryGetValue("adb_port", out field) && int.TryParse(Convert.ToString(field), out port) &&
                        port > 0 && port <= 65535)
                    {
                        serial = host + ":" + port;
                        state.Ports.Add(serial);
                    }
                    int index;
                    string id = info.TryGetValue("index", out field) ? Convert.ToString(field) : entry.Key;
                    if (int.TryParse(id, out index) && index >= 0) state.Instances[index] = serial;
                }
                else if (process) state.Starting = true;
            }
            return state;
        }

        private static MuMuState ReadMuMuWaiting(string manager, CancellationToken token, StringBuilder trace)
        {
            MuMuState state = ReadMuMu(manager, token, trace);
            int portRetries = 3;
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < MuMuStartWait)
            {
                bool waitingForPort = state.AnyAndroidStarted && state.Ports.Count == 0;
                if (waitingForPort ? portRetries-- <= 0 : state.AnyAndroidStarted || !state.Starting) break;
                if (token.WaitHandle.WaitOne(waitingForPort ? 400 : 500)) token.ThrowIfCancellationRequested();
                try { state = ReadMuMu(manager, token, trace); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { TraceLine(trace, "MuMuManager info: " + ex.Message); break; }
            }
            return state;
        }

        private static AdbDeviceList ReadDevices(string adb, CancellationToken token, StringBuilder trace)
        {
            var list = new AdbDeviceList();
            string listing = RunCommand(trace, adb, token, 10000, "devices");
            foreach (string line in listing.Split('\n'))
            {
                string[] parts = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                if (parts[1] == "device") list.Online.Add(parts[0]);
                else if (parts[1] == "offline") list.Offline.Add(parts[0]);
                else if (parts[1] == "unauthorized") list.Unauthorized.Add(parts[0]);
            }
            return list;
        }

        private static readonly SemaphoreSlim AdbGate = new SemaphoreSlim(1, 1);

        public static List<SkinSource> Find(CancellationToken token, List<string> notes)
        {
            return FindWithAdb(null, token, notes);
        }

        // An explicit executable confines discovery to that installation (including isolated tests).
        private static List<SkinSource> FindWithAdb(string adb, CancellationToken token, List<string> notes)
        {
            string log;
            return FindWithDiagnostics(adb, token, notes, out log);
        }

        internal static List<SkinSource> FindWithDiagnostics(string adb, CancellationToken token, List<string> notes, out string log)
        {
            AdbGate.Wait(token);
            try { return FindCore(adb, adb == null, token, notes); }
            finally
            {
                // Capture this scan before another caller can publish a newer log.
                log = LastDiagnosticLog;
                AdbGate.Release();
            }
        }

        private static List<SkinSource> FindCore(string adb, bool live, CancellationToken token, List<string> notes)
        {
            var trace = new StringBuilder();
            try
            {
                var info = new ProcessStartInfo { UseShellExecute = false };
                PrepareAdbEnvironment(info);
                foreach (string key in new[] { "USERPROFILE", "HOME", "ANDROID_USER_HOME", "TEMP", "TMP" })
                    TraceLine(trace, key + "=" + info.EnvironmentVariables[key]);
                adb = adb ?? LocateAdb();
                TraceLine(trace, "LocateAdb: " + (adb ?? "(not found)"));
                string manager = adb == null ? null : live ? LocateMuMuManager(adb) : LocalManager(adb);
                TraceLine(trace, "LocateMuMuManager: " + (manager ?? "(not found)"));
                return DiscoverSources(adb, manager, live ? info.EnvironmentVariables["TEMP"] : null, token, notes, trace);
            }
            catch (Exception ex)
            {
                TraceLine(trace, ex.Message);
                throw;
            }
            finally { LastDiagnosticLog = trace.ToString(); }
        }

        private static List<SkinSource> DiscoverSources(string adb, string manager, string liveTemp,
            CancellationToken token, List<string> notes, StringBuilder trace)
        {
            if (adb == null)
            {
                notes.Add("未找到 ADB，可安装 MuMu 或将 platform-tools 放到 tools 下。");
                return new List<SkinSource>();
            }
            var result = new List<SkinSource>();
            MuMuState mumu = new MuMuState();
            try { mumu = ReadMuMuWaiting(manager, token, trace); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { TraceLine(trace, ex.Message); notes.Add("读取 MuMu 状态失败：" + ex.Message); }

            var expected = mumu.Ports.Distinct().ToList();
            var devices = new AdbDeviceList();
            // Start independently of "connect". An unavailable host service must
            // never be reported as an empty list or as disabled Android debugging.
            bool recoveryTried = false, probed = false;
            var clock = new Stopwatch();
            bool start = true;
            while (true)
            {
                try
                {
                    if (start)
                    {
                        RunCommand(trace, adb, token, 10000, "start-server");
                        start = false;
                        clock.Restart();
                    }
                    foreach (string serial in expected)
                    {
                        if (devices.Online.Contains(serial) || devices.Unauthorized.Contains(serial)) continue;
                        try { RunCommand(trace, adb, token, 8000, "connect", serial); }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) { TraceLine(trace, "ADB connect: " + ex.Message); }
                    }
                    // Even a failed connect may exit with status 0. Check the
                    // actual transport and keep other online Android devices.
                    devices = ReadDevices(adb, token, trace);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    if (start && liveTemp != null) AppendDaemonLog(trace, liveTemp);
                    if (recoveryTried)
                    {
                        notes.Add((start ? "启动 ADB 服务失败：" : "读取 ADB 设备失败：") + ex.Message);
                        return result;
                    }
                    start = true;
                }

                bool pending = mumu.Instances.Values.Any(p => p == null ||
                    (!devices.Online.Contains(p) && !devices.Unauthorized.Contains(p)));
                if (!recoveryTried && (start || pending))
                {
                    recoveryTried = true;
                    if (token.WaitHandle.WaitOne(500)) token.ThrowIfCancellationRequested();
                    ConnectManager(mumu, devices, token, trace);
                    try
                    {
                        mumu = ReadMuMu(manager, token, trace);
                        expected = mumu.Ports.Distinct().ToList();
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { TraceLine(trace, "MuMu refresh: " + ex.Message); }
                    continue;
                }
                // Daemon errors have already returned or continued above.
                bool emulatorOnly = devices.Offline.Count > 0 && devices.Offline.All(p =>
                    p.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase));
                if (liveTemp != null && !probed && !start && devices.Online.Count == 0 && devices.Unauthorized.Count == 0 &&
                    (expected.Count == 0 || emulatorOnly))
                {
                    probed = true;
                    int[] ports = DiscoverMuMuListeningPorts();
                    TraceLine(trace, "DiscoverMuMuListeningPorts: [" + string.Join(", ", ports) + "]");
                    var extra = ports.Select(p => "127.0.0.1:" + p).Except(expected).ToList();
                    if (extra.Count > 0) { expected.AddRange(extra); continue; }
                }
                if (expected.Count == 0 || expected.Any(devices.Online.Contains) ||
                    expected.All(devices.Unauthorized.Contains) || clock.ElapsedMilliseconds >= AdbConnectWait) break;
                if (token.WaitHandle.WaitOne(500)) token.ThrowIfCancellationRequested();
            }

            if (devices.Online.Count == 0)
            {
                if (devices.Unauthorized.Count > 0)
                    notes.Add("请在安卓设备上确认 USB 调试授权。");
                else if (devices.Offline.Count > 0)
                    notes.Add("ADB 设备处于离线状态（" + string.Join("、", devices.Offline.ToArray()) +
                        "），请等待模拟器进入桌面后点“重新查找”。");
                else if (expected.Count > 0)
                    notes.Add("MuMu 已启动，但 ADB 没有返回在线设备；请确认 MuMu 的 ADB 调试已开启后点“重新查找”。");
                else if (mumu.Starting)
                    notes.Add("MuMu 仍在启动；请进入模拟器桌面后点“重新查找”。");
                else if (!mumu.ManagerFound)
                    notes.Add("未找到 MuMuManager，无法自动连接 MuMu；若使用 MuMu，请检查安装目录后点“重新查找”。");
                else if (!mumu.AnyProcess)
                    notes.Add("未检测到正在运行的 MuMu 模拟器；请先启动 MuMu 或连接安卓设备。");
                else if (mumu.AnyAndroidStarted && mumu.Ports.Count == 0)
                    notes.Add("MuMu 已启动，但没有取得 ADB 端口");
                else
                    notes.Add("MuMu 状态异常，未取得可用的 ADB 设备；请稍后点“重新查找”。");
                return result;
            }

            // Prefer the explicitly connected ports. MuMu also publishes the
            // same device as emulator-5554, so collapse both serials by the
            // Android device serial to avoid listing one instance twice.
            var ordered = new List<string>();
            foreach (string serial in expected) if (devices.Online.Contains(serial)) ordered.Add(serial);
            foreach (string serial in devices.Online) if (!ordered.Contains(serial)) ordered.Add(serial);
            var seenDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string serial in ordered)
            {
                string deviceId = serial;
                try
                {
                    string value = RunCommand(trace, adb, token, 4000, "-s", serial, "shell", "settings get secure android_id").Trim();
                    if (!string.IsNullOrEmpty(value) && !string.Equals(value, "null", StringComparison.OrdinalIgnoreCase))
                        deviceId = value;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { TraceLine(trace, ex.Message); }
                if (!seenDevices.Add(deviceId)) continue;
                try
                {
                    string scan = "for d in /sdcard/Android/data/*azurlane*/files/AssetBundles " +
                        "/sdcard/Android/data/*AzurLane*/files/AssetBundles /sdcard/Android/data/*blhx*/files/AssetBundles " +
                        "/sdcard/Android/data/com.YoStar.Azur*/files/AssetBundles; do " +
                        "if [ -d \"$d\" ]; then echo \"$d\"; fi; done";
                    foreach (string raw in RunCommand(trace, adb, token, 10000, "-s", serial, "shell", scan).Split('\n'))
                    {
                        string path = raw.Trim();
                        if (!Regex.IsMatch(path, @"^/sdcard/Android/data/[A-Za-z0-9_.]+/files/AssetBundles$")) continue;
                        if (!result.Any(s => s.Root == path && s.Serial == serial))
                            result.Add(new SkinSource { Serial = serial, Root = path, Adb = adb });
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { notes.Add(serial + " " + ex.Message); }
            }
            if (result.Count == 0)
                notes.Add("ADB 已连接设备，但未发现游戏目录；请确认游戏已下载资源并至少启动过一次。");
            return result;
        }

        private static void ConnectManager(MuMuState state, AdbDeviceList devices, CancellationToken token, StringBuilder trace)
        {
            foreach (var instance in state.Instances)
            {
                if (devices.Online.Contains(instance.Value) || devices.Unauthorized.Contains(instance.Value)) continue;
                try { RunCommand(trace, state.Manager, token, 8000, "adb", "-v", instance.Key.ToString(), "-c", "connect"); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { TraceLine(trace, "MuMuManager connect: " + ex.Message); }
            }
        }

        public static string Read(string adb, string serial, string root, CancellationToken token)
        {
            // stat emits one record per file. Run inside the exact root returned by Find.
            string command = "cd '" + root + "' && for d in painting paintings paintingface spinepainting live2d l2d; do " +
                "if [ -d \"$d\" ]; then find \"$d\" -maxdepth 1 -type f -print0 | xargs -0 -r stat -c '%s %n'; fi; done";
            return Exec(adb, token, 60000, "-s", serial, "shell", command);
        }

        public static void Pull(SkinSource source, BundleFile file, string dest, CancellationToken token)
        {
            Exec(source.Adb, token, 180000, "-s", source.Serial, "pull", source.Root + "/" + file.Relative, dest);
        }
    }

    internal sealed class SkinRequest
    {
        public SkinChoice OpenAfter;
        public SkinSource Source;
        public List<BundleFile> Files;
        public bool Faces;

        public void Prepare(string dir, CancellationToken token, Action<string> status)
        {
            int index = 0;
            foreach (var file in Files)
            {
                token.ThrowIfCancellationRequested();
                string dest = Path.Combine(dir, file.Category, file.Name);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                index++;
                if (status != null) status(string.Format("读取文件 {0}/{1}  {2}", index, Files.Count, file.Relative));
                if (Source.Remote) AndroidBridge.Pull(Source, file, dest, token);
                else
                {
                    string original = Path.Combine(Source.Root, file.Category, file.Name);
                    using (var from = File.OpenRead(original))
                    using (var to = File.Create(dest))
                        from.CopyToAsync(to, 81920, token).GetAwaiter().GetResult();
                }
                if (new FileInfo(dest).Length != file.Bytes)
                    throw new IOException("文件大小发生变化，请重新查找：" + file.Relative);
            }
        }
    }
}
