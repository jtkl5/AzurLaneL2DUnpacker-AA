using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AzurLaneL2D
{
    internal sealed class LiveRelation
    {
        public string Parameter { get; set; }
        public float[] Values { get; set; }
        public int? Mode { get; set; }
        public float? Smooth { get; set; }
        public float[] Range { get; set; }
    }

    internal sealed class LiveConstFit
    {
        public string Idle { get; set; }
        public float Target { get; set; }
    }

    internal sealed class LiveActiveStep
    {
        public string Action { get; set; }
        public float Time { get; set; }
    }

    internal sealed class LiveIdleList
    {
        public string Idle { get; set; }
        public string[] Actions { get; set; }
    }

    internal sealed class LiveApplyRange
    {
        public float Min { get; set; }
        public float Max { get; set; }
        public string Idle { get; set; }
    }

    internal sealed class LiveRelation104
    {
        public string Parameter { get; set; }
        public string Idle { get; set; }
        public float Target { get; set; }
        public float Time { get; set; }
        public int? Mode { get; set; }
    }

    internal sealed class LiveRule
    {
        public string[] HoldActions { get; set; }
        public float[] HoldSeconds { get; set; }
        public string ReleaseAction { get; set; }
        public string Id { get; set; }
        public bool Placeholder { get; set; }
        public int? RuleType { get; set; }
        public int? RuleId { get; set; }
        public int? SourceOrder { get; set; }
        public float? OffsetX { get; set; }
        public float? OffsetY { get; set; }
        public float? Revert { get; set; }
        public float? Smooth { get; set; }
        public float? RevertSmooth { get; set; }
        public float? StartValue { get; set; }
        public bool? RangeAbs { get; set; }
        public int? DragDirect { get; set; }
        public int? Mode { get; set; }
        public float[] Parts { get; set; }
        public int? PartsType { get; set; }
        public bool? RepeatFlag { get; set; }
        public string[] Enable { get; set; }
        public string[] Ignore { get; set; }
        public LiveIdleList[] IdleEnable { get; set; }
        public LiveIdleList[] IdleIgnore { get; set; }
        public LiveActiveStep[] ActiveList { get; set; }
        public string[] RevertIdle { get; set; }
        public bool? RevertActionIndex { get; set; }
        public bool? Down { get; set; }
        public float[] HoldNum { get; set; }
        public float? HoldTime { get; set; }
        public bool? HoldReset { get; set; }
        public string[] ClickCd { get; set; }
        public LiveConstFit[] ConstFit { get; set; }
        public string[] RemoveCom { get; set; }
        public LiveRelation104[] Relation104 { get; set; }
        public float[] Bounds { get; set; }
        public float? Target { get; set; }
        public string Input { get; set; }
        public int Type { get { return RuleType ?? (Sequence != null ? 6 : Actions != null && Actions.Length > 0 || Toggle.HasValue ? 2 : 0); } set { RuleType = value; } }
        public float LimitTime { get; set; }
        public string GateParameter { get; set; }
        public float? GateValue { get; set; }
        public float ChargeSeconds { get; set; }
        public string MoveInput { get; set; }
        public float MoveRate { get; set; }
        public float? MoveThreshold { get; set; }
        public string AtClip { get; set; }
        public string AtIdle { get; set; }
        public float AtFraction { get; set; }
        public float AtValue { get; set; }
        public float RevertSeconds { get; set; }
        public int SnapMode { get; set; }
        public int Cell { get; set; }
        public bool? Win { get; set; }
        public LiveListener Listener { get; set; }
        public string[] Actions { get; set; }
        public string[] Sequence { get; set; }
        public string[] ResetActions { get; set; }
        public LiveRelation[] Relations { get; set; }
        public string[] Next { get; set; }
        public bool Focus { get; set; }
        public string Parameter { get; set; }
        public string Horizontal { get; set; }
        public bool Keep { get; set; }
        public float[] Range { get; set; }
        public float? Toggle { get; set; }
        public bool Circle = false;
        public int Axis { get; set; }
    }

    internal sealed class LiveActionLimit
    {
        public string Parameter { get; set; }
        public float Minimum { get; set; }
        public float Maximum { get; set; }
        public string[] Blocked { get; set; }
    }

    internal sealed class LiveEntry
    {
        public InteractionStates Preset { get; set; }
        public Dictionary<string,string[]> Triggers { get; set; }
        public object Tips { get; set; }
        public LiveRule[] Rules { get; set; }
        public LiveActionLimit[] Limits { get; set; }
        public Dictionary<string,TimedInteraction> Timed { get; set; }
        public int Package { get; set; }
        public int Index { get; set; }
        public int SkinId { get; set; }
        public Dictionary<string,int> Delays { get; set; }
        public string Title { get; set; }
        public string Alternate { get; set; }
    }

    internal sealed class LiveSkinSnapshot
    {
        internal readonly string Source, Reason, Hash, Version;
        private readonly string content;
        internal LiveSkinSnapshot(string source, string reason, string hash, string version, LiveEntry entry)
        {
            Source = source; Reason = reason; Hash = hash; Version = version;
            if (entry != null) content = new JavaScriptSerializer { MaxJsonLength = 33554432 }.Serialize(entry);
        }

        // Mutable adapters receive a private working copy, never the catalog or snapshot.
        internal LiveEntry Copy()
        {
            return content == null ? null : new JavaScriptSerializer { MaxJsonLength = 33554432 }.Deserialize<LiveEntry>(content);
        }
    }

    internal static class LiveCatalog
    {
        private static readonly object Gate = new object();
        private static readonly string FilePath = Path.Combine(AppPaths.BaseDir,"data","live-catalog.json");
        private static readonly Dataset Official = new Dataset(FilePath);
        private static readonly Dataset Backup = new Dataset(Path.Combine(AppPaths.BaseDir,"data","live-catalog-fallback.json"));
        internal static DateTime Revision { get { return File.GetLastWriteTimeUtc(FilePath); } }

        // Same compact UTF-8, ordinal key order and JSON escaping as the compiler.
        private static void Canonical(StringBuilder output, object value)
        {
            var map = value as Dictionary<string,object>;
            var list = value as System.Collections.IList;
            if (map != null)
            {
                output.Append('{');
                bool first = true;
                foreach (string key in map.Keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    if (!first) output.Append(',');
                    first = false;
                    Canonical(output, key);
                    output.Append(':');
                    Canonical(output, map[key]);
                }
                output.Append('}');
            }
            else if (list != null)
            {
                output.Append('[');
                for (int i = 0; i < list.Count; i++)
                {
                    if (i != 0) output.Append(',');
                    Canonical(output, list[i]);
                }
                output.Append(']');
            }
            else if (value is string)
            {
                output.Append('"');
                foreach (char c in (string)value)
                {
                    int i = "\"\\\b\f\n\r\t".IndexOf(c);
                    if (i >= 0) output.Append('\\').Append("\"\\bfnrt"[i]);
                    else if (c < 32) output.Append("\\u").Append(((int)c).ToString("x4"));
                    else output.Append(c);
                }
                output.Append('"');
            }
            else if (value is bool) output.Append((bool)value ? "true" : "false");
            else output.Append(value == null ? "null" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
        }

        private static string Digest(Dictionary<string,object> data)
        {
            var text = new StringBuilder();
            Canonical(text, data);
            using (var hash = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "").ToLowerInvariant();
        }

        private sealed class Dataset
        {
            private readonly string path;
            private long stamp = -1, length;
            internal string Hash, Error, Version;
            private readonly Dictionary<string,LiveEntry> items = new Dictionary<string,LiveEntry>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string,string> issues = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string,LiveEntry> metadata = new Dictionary<string,LiveEntry>(StringComparer.OrdinalIgnoreCase);
            internal Dataset(string file) { path = file; }

            internal void Refresh()
            {
                try
                {
                    var file = new FileInfo(path);
                    long ticks = file.Exists ? file.LastWriteTimeUtc.Ticks : 0;
                    long size = file.Exists ? file.Length : 0;
                    if (stamp == ticks && length == size) return;
                    // Retain only last validated voice/form identifiers during a failed refresh.
                    // No rules, switches or timed stages are stored in the metadata map.
                    items.Clear(); issues.Clear();
                    stamp = ticks; length = size; Hash = ""; Version = "bare"; Error = null;
                    if (!file.Exists) { Error = "missing"; return; }
                    if (size > 33554432) throw new InvalidDataException("size");
                    var json = new JavaScriptSerializer { MaxJsonLength = 33554432 };
                    var root = json.DeserializeObject(File.ReadAllText(path)) as Dictionary<string,object>;
                    if (root == null) throw new InvalidDataException("root");
                    bool wrapped = root.ContainsKey("Entries") || root.ContainsKey("SchemaVersion");
                    var entries = root;
                    if (wrapped)
                    {
                        if (!(root["Source"] is string) || root["Revision"] == null) throw new InvalidDataException("source");
                        Version = Convert.ToString(root["SchemaVersion"]);
                        if (Version != "2") throw new InvalidDataException("schema");
                        Hash = (string)root["Sha256"];
                        root.Remove("Sha256");
                        if (!string.Equals(Hash, Digest(root), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("sha256");
                        entries = (Dictionary<string,object>)root["Entries"];
                        if (entries.Count != (int)root["SkinCount"]) throw new InvalidDataException("skin count");
                        int count = 0;
                        foreach (object value in entries.Values)
                        {
                            var row = value as Dictionary<string,object>;
                            object rules;
                            if (row == null || !row.TryGetValue("Rules", out rules) || !(rules is object[])) { count = -1; break; }
                            count += ((object[])rules).Length;
                        }
                        if (count >= 0 && count != (int)root["RuleCount"]) throw new InvalidDataException("rule count");
                    }
                    else Hash = Digest(root);
                    foreach (var pair in entries)
                    {
                        try
                        {
                            var row = (Dictionary<string,object>)pair.Value;
                            metadata[pair.Key] = json.ConvertToType<LiveEntry>(row.Where(x => x.Key == "Package" ||
                                x.Key == "SkinId" || x.Key == "Index" || x.Key == "Delays" || x.Key == "Title" ||
                                x.Key == "Alternate").ToDictionary(x => x.Key, x => x.Value));
                            var entry = json.ConvertToType<LiveEntry>(row);
                            Validate(entry, wrapped);
                            if (wrapped && this == Official) ValidateMappings(row, entry);
                            if (wrapped && (this == Backup) != (entry.Preset != null))
                                throw new InvalidDataException("unexpected rule source");
                            items[pair.Key] = entry;
                        }
                        catch (Exception ex) { issues[pair.Key] = "invalid skin " + ex.Message; }
                    }
                }
                catch (Exception ex)
                {
                    items.Clear(); issues.Clear();
                    Error = "invalid dataset " + ex.Message;
                }
            }

            internal LiveEntry Lookup(string key, bool meta = false)
            {
                LiveEntry item;
                if (items.TryGetValue(key, out item)) return item;
                return meta && metadata.TryGetValue(key, out item) ? item : null;
            }

            internal string Reason(string key)
            {
                string issue;
                return Error ?? (issues.TryGetValue(key, out issue) ? issue : "skin absent");
            }
        }

        private static void ValidateMappings(Dictionary<string,object> row, LiveEntry entry)
        {
            // Omitted/placeholder drawables and virtual input channels are legitimate
            // upstream. A lost binding that the input did declare is a broken skin.
            var rows = (object[])row["Rules"];
            for (int i = 0; i < rows.Length; i++)
            {
                var item = (Dictionary<string,object>)rows[i];
                object rawValue, name;
                if (!item.TryGetValue("Raw", out rawValue)) continue;
                var raw = (Dictionary<string,object>)rawValue;
                var rule = entry.Rules[i];
                if (raw.TryGetValue("draw_able_name", out name) && !string.IsNullOrEmpty(name as string) &&
                    rule.Id != (string)name) throw new InvalidDataException("drawable");
                if (raw.TryGetValue("parameter", out name) && !string.IsNullOrEmpty(name as string) &&
                    !rule.Placeholder && string.IsNullOrEmpty(rule.Parameter)) throw new InvalidDataException("parameter");
                object active;
                if (raw.TryGetValue("action_trigger_active", out active) && active is Dictionary<string,object> &&
                    ((Dictionary<string,object>)active).ContainsKey("idle") && rule.Next.Length == 0)
                    throw new InvalidDataException("missing idle");
                object trigger;
                if (raw.TryGetValue("action_trigger", out trigger) && trigger is Dictionary<string,object> &&
                    ((Dictionary<string,object>)trigger).TryGetValue("action", out name) &&
                    (!string.IsNullOrEmpty(name as string) || name is object[] && ((object[])name).Length > 0) &&
                    (rule.Actions == null || rule.Actions.Length == 0)) throw new InvalidDataException("action");
            }
        }

        private static bool BadNames(string[] names)
        {
            return names != null && names.Any(string.IsNullOrWhiteSpace);
        }

        private static void Validate(LiveEntry entry, bool wrapped)
        {
            if (entry.Rules == null) throw new InvalidDataException("rules");
            if (entry.Preset != null)
            {
                var state = entry.Preset;
                if (state.Switches != null && state.Switches.Values.Any(x => x == null || string.IsNullOrEmpty(x.Parameter)) ||
                    state.ActiveIn != null && state.ActiveIn.Values.Any(x => x == null || BadNames(x)) ||
                    state.Timed != null && state.Timed.Values.Any(x => x == null || x.ResumeAfter == null && !(x.Threshold > 0 && x.Threshold <= 1)) ||
                    entry.Triggers != null && entry.Triggers.Values.Any(x => x == null || BadNames(x)))
                    throw new InvalidDataException("preset");
            }
            foreach (var r in entry.Rules)
            {
                if (r == null || r.Type < 0 || r.Type > 16 || r.Type == 14 ||
                    BadNames(r.Next) || BadNames(r.Enable) || BadNames(r.Ignore) ||
                    (r.Next != null && r.Next.Any(x => !CubismModel.IsIdle(x))) ||
                    (r.Enable == null) != (r.Ignore == null))
                    throw new InvalidDataException("activity");
                // Preserve raw offsets for diagnostics. Quarantine invalid axis hints in older catalogs.
                if ((r.OffsetX.GetValueOrDefault() != 0 && !L2dRuleEngine.IsValidOffset(r.OffsetX)) ||
                    (r.OffsetY.GetValueOrDefault() != 0 && !L2dRuleEngine.IsValidOffset(r.OffsetY)))
                    System.Diagnostics.Trace.WriteLine("Ignoring invalid drag offset for rule " + r.RuleId);
                if (r.Type == 2) { r.HoldNum = null; r.HoldTime = null; }
                if (!L2dRuleEngine.Axis(r, true) && !L2dRuleEngine.Axis(r, false)) r.Axis = 0;
                if (wrapped && entry.Preset == null && (r.Next == null || r.Next.Length > 0 && r.Enable == null))
                    throw new InvalidDataException("missing activity");
                if (r.Id == null || r.Type == 1 && (r.HoldNum == null || r.HoldTime == null) && wrapped ||
                    r.Type == 4 && wrapped && (r.HoldNum == null || r.HoldNum.Length < 2 || r.Horizontal == null) || (r.Type == 6 && (r.Sequence == null || r.Sequence.Length == 0)) ||
                    (r.Type == 9 && (!r.GateValue.HasValue || string.IsNullOrEmpty(r.GateParameter))) ||
                    (r.Type == 2 && !r.Placeholder && (r.Actions == null || r.Actions.Length == 0) &&
                        string.IsNullOrEmpty(r.Parameter) && r.Listener == null && r.Target == null && entry.Preset == null) ||
                    (r.Type == 0 && r.Id.Length > 0 && string.IsNullOrEmpty(r.Parameter)) ||
                    (r.Type == 2 && r.Id.Length == 0 && r.Actions != null && r.Actions.Length > 0) ||
                    BadNames(r.Actions) || (r.Type == 5 && r.ConstFit == null) ||
                    (r.Type == 7 && (r.Listener == null || r.Listener.Changes == null)) ||
                    (r.Type == 3 && (r.HoldActions == null || r.HoldSeconds == null || r.HoldSeconds.Length != r.HoldActions.Length)))
                    throw new InvalidDataException("mapping");
                foreach (var row in (r.IdleEnable ?? new LiveIdleList[0]).Concat(r.IdleIgnore ?? new LiveIdleList[0]))
                    if (row == null || !CubismModel.IsIdle(row.Idle) || row.Actions == null || BadNames(row.Actions))
                        throw new InvalidDataException("idle lists");
            }
        }

        internal static LiveEntry Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            lock (Gate)
            {
                Official.Refresh();
                return Official.Lookup(key, true);
            }
        }

        internal static LiveSkinSnapshot ResolveForSkin(CubismModel live, InteractionStates legacyPreset = null)
        {
            lock (Gate)
            {
                Official.Refresh(); Backup.Refresh();
                string key = live.Key, mode = Environment.GetEnvironmentVariable("AZURLANE_L2D_SOURCE");
                var selected = Official;
                var entry = Official.Lookup(key);
                string reason = entry == null ? Official.Reason(key) : "valid";
                string source = "official";
                // An empty interaction table is metadata-only when a complete preset exists.
                if (mode != "official" && mode != "legacy" && entry != null && entry.Rules.Length == 0 && Backup.Lookup(key) != null)
                {
                    entry = null;
                    reason = "official metadata only";
                }
                if (mode == "legacy") source = "legacy";
                else if (mode == "fallback" || (entry == null && mode != "official"))
                {
                    selected = Backup;
                    source = "fallback";
                    entry = Backup.Lookup(key);
                    if (mode == "fallback") reason = "forced";
                    if (entry == null) reason += " / " + Backup.Reason(key);
                }
                if (entry == null && mode != "legacy") source = "basic";
                if (entry != null && entry.Rules.Any(r => !r.RuleType.HasValue ||
                    (source == "official" && (!r.Smooth.HasValue || !r.OffsetX.HasValue || !r.OffsetY.HasValue))))
                    reason += " / optional fields missing";
                if (mode == "legacy" && entry == null && legacyPreset != null) entry = new LiveEntry { Preset=legacyPreset, Rules=new LiveRule[0] };
                var snapshot = new LiveSkinSnapshot(source, reason, selected.Hash, selected.Version, entry);
                var record = new JavaScriptSerializer { MaxJsonLength = 33554432 }.Serialize(new { Skin=key, Source=source, Reason=reason,
                    Version=selected.Version, Sha256=selected.Hash });
                try { File.AppendAllText(Path.Combine(AppPaths.BaseDir, "live-catalog.log"), record + Environment.NewLine); }
                catch (IOException) { Debug.WriteLine(record); }
                catch (UnauthorizedAccessException) { Debug.WriteLine(record); }
                return snapshot;
            }
        }

        private static bool Known(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (Get(key) != null) return true;
            lock (Gate) { Backup.Refresh(); return Backup.Lookup(key) != null; }
        }

        internal static string ModelKey(string file, Dictionary<string,object> doc)
        {
            string name = Path.GetFileName(file);
            const string suffix = ".model3.json";
            string key = name.Substring(0,name.Length-suffix.Length).ToLowerInvariant();
            if (Known(key)) return key;
            object value;
            var refs = doc.TryGetValue("FileReferences",out value) ? value as Dictionary<string,object> : null;
            string moc = refs!=null && refs.TryGetValue("Moc",out value) ? value as string : null;
            string title = doc.TryGetValue("Name",out value) ? value as string : null;
            foreach (var candidate in new[] { Path.GetFileNameWithoutExtension(moc), title, Path.GetFileName(Path.GetDirectoryName(file)) })
                if (Known(candidate)) return candidate.ToLowerInvariant();
            return key;
        }

        // The updater reads the two CN tables and fills controls omitted by the
        // template's id list from their skin group. Only the derived index is replaced.
        internal static async Task<string> Update(bool force)
        {
            try
            {
                string stamp = FilePath + ".checked";
                if (!force && File.Exists(FilePath) && File.Exists(stamp) &&
                    DateTime.UtcNow - File.GetLastWriteTimeUtc(stamp) < TimeSpan.FromHours(12)) return null;
                string script = Path.Combine(AppPaths.BaseDir,"tools","PaintingExtractor","live_catalog.py");
                return await Task.Run(delegate
                {
                    var info = new ProcessStartInfo(AppPaths.PaintingRuntimePath,
                        "-B -X utf8 " + Extractor.QuoteArg(script) + " " + Extractor.QuoteArg(FilePath)) {
                        UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=AppPaths.BaseDir,
                        RedirectStandardOutput=true, RedirectStandardError=true, StandardOutputEncoding=Encoding.UTF8
                    };
                    using (var child = Process.Start(info))
                    {
                        var output = child.StandardOutput.ReadToEndAsync();
                        var error = child.StandardError.ReadToEndAsync();
                        // Large CN tables may keep streaming past 100 s on slower links.
                        // The downloader also limits each stalled socket read.
                        if (!child.WaitForExit((int)TimeSpan.FromMinutes(4).TotalMilliseconds))
                        {
                            child.Kill();
                            throw new TimeoutException();
                        }
                        if (child.ExitCode!=0 || !File.Exists(FilePath)) throw new IOException(error.Result);
                        File.WriteAllText(stamp, DateTime.UtcNow.ToString("o"));
                        return output.Result.Trim();
                    }
                });
            }
            catch (Exception) { return "更新未完成，继续使用本地配置。请检查网络及 data 目录写入权限。"; }
        }

        internal static InteractionStates Link(CubismModel live, InteractionStates preset)
        {
            LiveEntry entry = live.RuleEntry;
            if (!live.IsLegacy)
            {
                if (entry != null && entry.Preset != null) return entry.Preset;
                preset = null;
            }
            if (entry == null) return preset;
            var state = preset ?? new InteractionStates();
            var cmp = StringComparer.OrdinalIgnoreCase;
            if (state.Actions == null) state.Actions = new Dictionary<string,string>(cmp);
            if (state.After == null) state.After = new Dictionary<string,string>(cmp);
            if (state.Focus == null) state.Focus = new Dictionary<string,string>(cmp);
            if (state.Switches == null) state.Switches = new Dictionary<string,TouchSwitch>(cmp);
            if (state.Alternatives == null) state.Alternatives = new Dictionary<string,string[]>(cmp);
            LinkTimed(live, entry, state);
            state.Board = InteractionBoard.Link(live, entry.Rules);
            foreach (var rule in entry.Rules ?? new LiveRule[0])
            {
                if (rule == null || !live.HasDrawable(rule.Id)) continue;
                string id = live.DrawableIds.First(x=>cmp.Equals(x,rule.Id));
                // A hold may have no matching numbered clip. Register the target
                // without converting the last (release) step to a tap.
                if (rule.Type == 3 && rule.HoldActions != null && rule.HoldActions.Length > 0 &&
                    (rule.ReleaseAction == null || InteractionProfile.Find(live, rule.ReleaseAction).Length > 0) &&
                    rule.HoldActions.All(a => InteractionProfile.Find(live, a).Length > 0))
                {
                    string first = InteractionProfile.Find(live, rule.HoldActions[0]);
                    if (!state.Actions.ContainsKey(id) && (rule.ReleaseAction != null ||
                        (id.Length >= "TouchIdle".Length && InteractionProfile.DefaultAction(live, id).Length == 0)))
                        state.Actions[id] = first;
                    if (rule.HoldActions.Length == 1 && rule.Next != null && rule.Next.Length == 1 &&
                        !state.After.ContainsKey(first) && InteractionProfile.Find(live, rule.Next[0]).Length > 0)
                        state.After[first] = InteractionProfile.Find(live, rule.Next[0]);
                }
                // A type-10 action is the timeout outcome, never a tap choice.
                // Its destination still belongs in After, independently of the
                // successful type-2 rule on this same drawable.
                if (rule.Type == 10)
                {
                    string destination = rule.Next != null && rule.Next.Length == 1 ?
                        InteractionProfile.Find(live, rule.Next[0]) : "";
                    if (destination.Length > 0)
                        foreach (string candidate in rule.Actions ?? new string[0])
                        {
                            string action = InteractionProfile.Find(live, candidate);
                            if (action.Length > 0 && !CubismModel.IsIdle(action) && !state.After.ContainsKey(action))
                                state.After[action] = destination;
                        }
                    continue;
                }
                // A type-6 list is ordered, including repeated and empty actions.
                // Leave unresolved sequences to the existing action/parameter fallback.
                if (InteractionSequence.Supported(live, rule))
                {
                    if (!state.Actions.ContainsKey(id) && !state.Switches.ContainsKey(id))
                        state.Actions[id] = string.IsNullOrEmpty(rule.Sequence[0]) ? "" : InteractionProfile.Find(live, rule.Sequence[0]);
                    continue;
                }
                var actions = (rule.Actions ?? new string[0]).Select(a=>InteractionProfile.Find(live,a))
                    .Where(a=>a.Length>0).Distinct(cmp).ToArray();
                string next = rule.Next!=null && rule.Next.Length==1 ? InteractionProfile.Find(live,rule.Next[0]) : "";
                if (actions.Length>0)
                {
                    if (!state.Actions.ContainsKey(id) && !state.Switches.ContainsKey(id))
                    {
                        state.Actions[id] = actions[0];
                    }
                    if (actions.Length>1 && !state.Alternatives.ContainsKey(id)) state.Alternatives[id]=actions;
                    if (rule.Next != null && rule.Next.Length > 1)
                    {
                        var targets = rule.Next.Where(CubismModel.IsIdle).Select(n => InteractionProfile.Find(live, n))
                            .Where(n => n.Length > 0).Distinct(cmp).ToArray();
                        if (state.CycleAfter == null) state.CycleAfter = new Dictionary<string,string[]>(cmp);
                        foreach (string action in actions)
                            if (targets.Length > 0 && !CubismModel.IsIdle(action) &&
                                !state.After.ContainsKey(action) && !state.CycleAfter.ContainsKey(action))
                                state.CycleAfter[action] = targets;
                    }
                    if (next.Length>0)
                    {
                        foreach (string action in actions)
                        {
                            if (cmp.Equals(action,"idle"))
                            {
                                // An explicit idle destination also applies to ordinary clicks
                                // without idle_focus. Never route all "idle" actions globally.
                                if ((rule.Focus || rule.Type == 2) && !state.Focus.ContainsKey(id)) state.Focus[id]=next;
                            }
                            else if (!state.After.ContainsKey(action)) state.After[action]=next;
                        }
                    }
                }
                else if (live.HasParameter(rule.Parameter) && !state.Actions.ContainsKey(id) &&
                    !state.Switches.ContainsKey(id) && (rule.Toggle.HasValue || rule.Range!=null && rule.Range.Length>=2))
                {
                    if (preset!=null && !rule.Toggle.HasValue && InteractionProfile.Find(live,rule.Parameter).Length>0) continue;
                    if (!rule.Toggle.HasValue && (rule.Axis==0 || (!L2dRuleEngine.Axis(rule,true) && !L2dRuleEngine.Axis(rule,false)))) continue;
                    var control = new TouchSwitch { Parameter=rule.Parameter,
                        Target=rule.Toggle ?? rule.Range[rule.Range.Length-1], ResetOn=new string[0] };
                    if (!rule.Toggle.HasValue)
                    {
                        control.DragAxis=rule.Axis;
                        control.Steps=live.ParameterStops(rule.Parameter, rule.Range);
                        if (control.Steps.Length<2) continue;
                        control.Target=control.Steps.Last();
                        control.KeepPosition=rule.Keep;
                        if (live.HasParameter(rule.Horizontal))
                        {
                            var stops=live.ParameterStops(rule.Horizontal,rule.Range);
                            if (stops.Length>=2) control.Horizontal=new TouchSwitch {Parameter=rule.Horizontal,
                                Steps=stops,Target=stops.Last(),KeepPosition=rule.Keep,DragAxis=2,ResetOn=new string[0]};
                        }
                    }
                    state.Switches[id]=control;
                }
            }
            // Several ordinary click rows can share one drawable. Do not flatten
            // gated, timer, drag or sequence rules into this rotation.
            foreach (var group in (entry.Rules ?? new LiveRule[0]).Where(r => r != null &&
                !string.IsNullOrEmpty(r.Id)).GroupBy(r => r.Id, cmp))
            {
                string bound;
                if (group.Count() < 2 || group.Any(r => r.Type != 2 || r.Focus || r.Actions == null ||
                    r.Actions.Length != 1 || CubismModel.IsIdle(r.Actions[0])) ||
                    !state.Actions.TryGetValue(group.Key, out bound) || state.Alternatives.ContainsKey(group.Key) ||
                    state.Switches.ContainsKey(group.Key)) continue;
                var choices = group.Select(r => InteractionProfile.Find(live, r.Actions[0]))
                    .Where(a => a.Length > 0).Distinct(cmp).ToArray();
                if (choices.Length > 1 && choices.Contains(bound, cmp))
                    state.Alternatives[group.Key] = new[] { bound }.Concat(choices.Where(a => !cmp.Equals(a, bound))).ToArray();
            }
            return state.Actions.Count==0 && state.Switches.Count==0 &&
                (state.Timed==null || state.Timed.Count==0) ? preset : state;
        }

        private static void LinkTimed(CubismModel live, LiveEntry entry, InteractionStates state)
        {
            if (entry.Timed == null) return;
            var cmp = StringComparer.OrdinalIgnoreCase;
            foreach (var pair in entry.Timed)
            {
                // Presets can also describe resumable drag stages, such as the
                // Golden Hind. Keep the complete preset instead of merging fields.
                if (state.Timed != null && state.Timed.Keys.Any(k => cmp.Equals(k, pair.Key))) continue;
                var timed = pair.Value;
                if (timed == null || !CubismModel.IsIdle(pair.Key) ||
                    float.IsNaN(timed.Threshold) || float.IsInfinity(timed.Threshold) ||
                    timed.Threshold <= 0 || timed.Threshold > 1) continue;
                if (timed.Automatic)
                {
                    if (!string.IsNullOrEmpty(timed.Target)) continue;
                }
                else if (string.IsNullOrEmpty(timed.Target) || !live.HasDrawable(timed.Target)) continue;
                string idle = InteractionProfile.Find(live, pair.Key);
                string hit = InteractionProfile.Find(live, timed.HitAction);
                string follow = InteractionProfile.Find(live, timed.Follow);
                if (idle.Length == 0 || (!timed.Automatic && follow.Length == 0)) continue;
                if (timed.Branches == null && !timed.Automatic && hit.Length == 0) continue;
                string nextIdle = InteractionProfile.Find(live, timed.NextIdle);
                if (timed.Automatic && timed.Branches == null && (follow.Length == 0 || cmp.Equals(idle, follow) ||
                    (!CubismModel.IsIdle(follow) && !CubismModel.IsIdle(nextIdle)))) continue;
                if (timed.Branches != null)
                {
                    var branches = timed.Branches;
                    if (branches.Length == 0 || branches.Any(b => b == null || !live.HasParameter(b.Parameter) ||
                        !(b.Minimum < b.Maximum) || float.IsInfinity(b.Minimum) || float.IsInfinity(b.Maximum) ||
                        b.Parameter != branches[0].Parameter || InteractionProfile.Find(live, b.Action).Length == 0))
                        continue;
                    if (timed.Automatic && branches.Any(b => !CubismModel.IsIdle(b.NextIdle) ||
                        InteractionProfile.Find(live, b.NextIdle).Length == 0)) continue;
                    if (branches.Skip(1).Where((b, i) => b.Minimum < branches[i].Maximum).Any()) continue;
                }
                string target = timed.Automatic ? null : live.DrawableIds.First(x => cmp.Equals(x, timed.Target));
                if (state.Timed == null) state.Timed = new Dictionary<string,TimedInteraction>(cmp);
                // Copy resolved names into the profile; never mutate the shared catalog.
                state.Timed[idle] = new TimedInteraction { Target = target, HitAction = hit,
                    Automatic = timed.Automatic, Branches = timed.Branches, NextIdle = nextIdle,
                    Threshold = timed.Threshold, Follow = follow, StepLabel = timed.StepLabel, Result = timed.Result };
            }
        }
    }
}
