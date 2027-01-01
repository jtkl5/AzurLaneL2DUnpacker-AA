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
        public int Mode { get; set; }
        public float Smooth { get; set; }
        public float[] Range { get; set; }
    }

    internal sealed class LiveRule
    {
        public string[] HoldActions { get; set; }
        public float[] HoldSeconds { get; set; }
        public string ReleaseAction { get; set; }
        public string Id { get; set; }
        public int Type { get; set; }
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

    internal static class LiveCatalog
    {
        private static readonly object Gate = new object();
        private static readonly string FilePath = Path.Combine(AppPaths.BaseDir,"data","live-catalog.json");
        private static Dictionary<string,LiveEntry> entries;
        private static DateTime loaded;
        internal static DateTime Revision { get { return File.GetLastWriteTimeUtc(FilePath); } }

        internal static LiveEntry Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            lock (Gate)
            {
                if (entries == null || loaded != Revision)
                {
                    try
                    {
                        var time = Revision;
                        var json = new JavaScriptSerializer { MaxJsonLength = 8*1024*1024 };
                        var data = json.Deserialize<Dictionary<string,LiveEntry>>(File.ReadAllText(FilePath));
                        if (data != null) entries = new Dictionary<string,LiveEntry>(data,StringComparer.OrdinalIgnoreCase);
                        loaded = time;
                    }
                    catch (Exception) { loaded = Revision; }
                    if (entries == null) entries = new Dictionary<string,LiveEntry>();
                }
                LiveEntry item;
                return entries.TryGetValue(key,out item) ? item : null;
            }
        }

        internal static string ModelKey(string file, Dictionary<string,object> doc)
        {
            string name = Path.GetFileName(file);
            const string suffix = ".model3.json";
            string key = name.Substring(0,name.Length-suffix.Length).ToLowerInvariant();
            if (Get(key)!=null) return key;
            object value;
            var refs = doc.TryGetValue("FileReferences",out value) ? value as Dictionary<string,object> : null;
            string moc = refs!=null && refs.TryGetValue("Moc",out value) ? value as string : null;
            string title = doc.TryGetValue("Name",out value) ? value as string : null;
            foreach (var candidate in new[] { Path.GetFileNameWithoutExtension(moc), title, Path.GetFileName(Path.GetDirectoryName(file)) })
                if (Get(candidate)!=null) return candidate.ToLowerInvariant();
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
            LiveEntry entry = Get(live.Key);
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
                        if (id.StartsWith("TouchDrag",StringComparison.OrdinalIgnoreCase) &&
                            actions[0].StartsWith("touch_drag",StringComparison.OrdinalIgnoreCase))
                        {
                            if (state.Drags==null) state.Drags=new Dictionary<string,string>(cmp);
                            if (!state.Drags.ContainsKey(id)) state.Drags[id]=actions[0];
                        }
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
                    if (!rule.Toggle.HasValue && rule.Axis==0) continue;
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
