using System;
using System.Collections.Generic;
using System.Linq;

namespace AzurLaneL2D
{
    internal enum ZoneCapability { None, Click, DragVertical, DragHorizontal, DragFree, Hold, ClickAndDrag }

    internal sealed class DragTrackState
    {
        internal readonly int Index;
        internal readonly float Start;
        internal readonly LiveRule Rule;
        internal float CurrentValue, TargetValue, Anchor;
        internal int Step;
        internal long Owner;
        internal bool Dragging, Returning;
        private float delay = -1, elapsed, from, duration;

        internal DragTrackState(int index, float initial, LiveRule rule)
        {
            Index = index;
            Rule = rule;
            Start = rule.StartValue ?? initial;
            Reset();
        }

        internal static int Nearest(float[] parts, float value, int type)
        {
            int best = 0;
            float score = float.PositiveInfinity;
            for (int i = 0; parts != null && i < parts.Length; i++)
            {
                float delta = parts[i] - value;
                if (type == 2 && delta > 0 || type == 3 && delta < 0) continue;
                if (Math.Abs(delta) < score) { best = i; score = Math.Abs(delta); }
            }
            if (float.IsInfinity(score) && type != 1) return Nearest(parts, value, 1);
            return best;
        }

        internal void Reset()
        {
            CurrentValue = TargetValue = Anchor = Start;
            Step = Nearest(Rule.Parts, Start, 1);
            Dragging = Returning = false;
            Owner = 0; delay = -1; duration = 0;
        }

        internal void Set(float value, long owner, bool returning)
        {
            Owner = owner;
            Returning = returning;
            delay = -1;
            from = CurrentValue;
            elapsed = 0;
            duration = (returning ? Rule.RevertSmooth : Rule.Smooth).GetValueOrDefault() * .001f;
            TargetValue = value;
            if (duration <= 0) CurrentValue = value;
        }

        internal static float Project(LiveRule rule, float start, float distance, float offset)
        {
            float v = start + distance / offset;
            if (rule.DragDirect == 1) v = Math.Max(0, v);
            if (rule.DragDirect == 2) v = Math.Min(0, v);
            if (rule.RangeAbs == true) v = Math.Abs(v);
            var bounds = rule.Bounds ?? rule.Range;
            if (bounds != null && bounds.Length >= 2)
                v = Math.Max(bounds[0], Math.Min(bounds[bounds.Length - 1], v));
            return v;
        }

        internal void Drag(float distance, float offset, long owner, bool end)
        {
            if (!Dragging) Anchor = Returning ? CurrentValue : TargetValue;
            Dragging = !end;
            float value = Project(Rule, Anchor, distance, offset);
            if (end && Rule.Parts != null && Rule.Parts.Length > 0)
            {
                Step = Nearest(Rule.Parts, value, Rule.PartsType ?? 1);
                value = Rule.Parts[Step];
            }
            if (value != TargetValue || end || Owner == 0 || Returning) Set(value, owner, false);
            if (end) Release();
        }

        internal void Release()
        {
            Dragging = false;
            Anchor = TargetValue;
            delay = (Rule.Revert ?? (Rule.Keep ? -1 : 0)) * .001f;
            if (delay == 0) Set(Start, Owner, true);
        }

        internal void Settle() { duration = 0; CurrentValue = TargetValue; }

        internal void Advance(float dt)
        {
            if (Owner == 0) return;
            if (delay >= 0 && (delay -= dt) <= 0)
            {
                dt = -delay;
                Set(Start, Owner, true);
            }
            elapsed += dt;
            CurrentValue = elapsed >= duration ? TargetValue : from + (TargetValue - from) * (elapsed / duration);
            if (Returning && CurrentValue == Start) Reset();
        }
    }

    internal sealed class RuleSlot
    {
        internal LiveRule Rule;
        internal DragTrackState Main, Horizontal;
        internal float Held, Cooldown, LastDisplacement;
        internal bool Fired;
    }

    internal sealed class L2dRuleEngine
    {
        private readonly CubismModel live;
        private readonly List<RuleSlot> slots = new List<RuleSlot>();
        private readonly Dictionary<string,List<RuleSlot>> zones = new Dictionary<string,List<RuleSlot>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<DragTrackState> tracks = new List<DragTrackState>();
        private static readonly List<RuleSlot> Empty = new List<RuleSlot>();
        private static readonly StringComparer Cmp = StringComparer.OrdinalIgnoreCase;
        internal readonly LiveSkinSnapshot Snapshot;
        internal readonly InteractionEvents Events = new InteractionEvents();
        internal readonly InteractionSequence Sequence = new InteractionSequence();
        private InteractionProfile profile;
        private string idle = "idle", clip;
        private string[] enable, ignore;
        private LiveRule pending;
        internal bool AppliedClick { get; private set; }
        internal string Destination(string action)
        {
            if (pending == null || !Contains(pending.Actions, action) || pending.Next == null || pending.Next.Length != 1)
                return null;
            string target = InteractionProfile.Find(live, pending.Next[0]);
            return target.Length == 0 ? null : target;
        }
        private long serial;
        private readonly Queue<string> ready = new Queue<string>();
        private sealed class Scheduled
        {
            internal float Delay;
            internal string Action;
            internal LiveRelation104 Link;
        }
        private readonly List<Scheduled> scheduled = new List<Scheduled>();
        private readonly Dictionary<int,DragTrackState> linked = new Dictionary<int,DragTrackState>();
        private readonly bool official;

        internal L2dRuleEngine(CubismModel model, LiveSkinSnapshot snapshot)
        {
            live = model; Snapshot = snapshot;
            official = snapshot.Source == "official";
            if (!official) return;
            foreach (var r in live.RuleEntry.Rules.OrderBy(x => x.SourceOrder).ThenBy(x => x.RuleId))
            {
                var s = new RuleSlot { Rule=r, Main=Track(r.Parameter, r), Horizontal=Track(r.Horizontal, r) };
                // Some gesture rows have only a displacement threshold (no parameter output).
                if ((r.Type == 1 || r.Type == 4) && s.Main == null)
                {
                    s.Main = new DragTrackState(-1, 0, r);
                    tracks.Add(s.Main);
                }
                slots.Add(s);
                if (string.IsNullOrEmpty(r.Id)) continue;
                List<RuleSlot> group;
                if (!zones.TryGetValue(r.Id, out group)) zones[r.Id] = group = new List<RuleSlot>();
                group.Add(s);
            }
        }

        internal void Attach(InteractionProfile current)
        {
            profile = current;
            Refresh();
        }

        private DragTrackState Track(string name, LiveRule rule)
        {
            int i = live.ParameterIndex(name);
            if (i < 0) return null;
            var track = new DragTrackState(i, live.Initial(i), rule);
            tracks.Add(track);
            return track;
        }

        private List<RuleSlot> Group(string id)
        {
            List<RuleSlot> group;
            return id != null && zones.TryGetValue(id, out group) ? group : Empty;
        }

        internal bool HasZone(string id) { return Group(id).Count > 0; }
        private static bool Contains(string[] list, string value) { return list != null && list.Contains(value, Cmp); }
        internal bool Allows(string name)
        {
            return string.IsNullOrEmpty(name) || !Contains(ignore, name) &&
                (enable == null || enable.Length == 0 || Contains(enable, name));
        }

        internal bool IsRuleBlockedBySameIdle(LiveRule r)
        {
            return r.Type == 2 && r.RepeatFlag != true && !r.Toggle.HasValue && r.Sequence == null &&
                r.Next != null && r.Next.Length != 0 && r.Next.All(n => Cmp.Equals(n, idle)) &&
                (r.Focus || !Cmp.Equals(idle, "idle") && (r.Enable != null && r.Enable.Length > 0 ||
                 r.Ignore != null && r.Ignore.Length > 0 || Contains(r.Actions, "idle")));
        }

        private bool Available(LiveRule r)
        {
            return !IsRuleBlockedBySameIdle(r) && (r.Actions == null || r.Actions.Length == 0 ||
                IsHomeReturn(r) || r.Actions.Any(a => Allows(a) || Cmp.Equals(a, "idle") && r.Next != null && r.Next.Any(Allows)));
        }

        // A focus rule that returns to the main waiting scene declares no scene
        // condition of its own. Sub-scene whitelists only list in-scene targets,
        // so they must never withhold that exit.
        private static bool IsHomeReturn(LiveRule r)
        {
            return r != null && r.Focus && Contains(r.Actions, "idle") &&
                Contains(r.Next, "idle") && !Contains(r.Ignore, "idle") &&
                (r.Enable == null || r.Enable.Length == 0 || Contains(r.Enable, "idle"));
        }

        internal bool ReturnsHome(TouchZone zone)
        {
            if (zone == null || zone.ManualClick) return false;
            return Group(zone.Drawable).Any(s => IsHomeReturn(s.Rule));
        }

        internal static bool IsValidOffset(float? offset)
        {
            return offset.HasValue && !float.IsNaN(offset.Value) && !float.IsInfinity(offset.Value)
                && offset.Value != 0f && Math.Abs(offset.Value) < 5000f;
        }

        private static bool IsContinuousRange(LiveRule r)
        {
            var bounds = r.Bounds ?? r.Range;
            return bounds != null && bounds.Length >= 2 && bounds[bounds.Length - 1] - bounds[0] > 2f;
        }

        internal static bool Axis(LiveRule r, bool x)
        {
            if (r.Type != 0 && r.Type != 1 && r.Type != 2 && r.Type != 4) return false;
            float? offset = x ? r.OffsetX : r.OffsetY;
            if (r.Type == 2)
                return !string.IsNullOrEmpty(r.Parameter) && IsContinuousRange(r) && IsValidOffset(offset)
                    && (Math.Abs(offset.Value) <= 100f || !string.IsNullOrEmpty(r.Horizontal));
            if (!string.IsNullOrEmpty(r.Horizontal) || r.Type == 4 || r.Circle) return true;
            if (IsValidOffset(offset)) return true;
            if (offset.GetValueOrDefault() != 0 || IsValidOffset(x ? r.OffsetY : r.OffsetX)) return false;
            return Math.Abs((long)r.Axis) == (x ? 2 : 1) || r.Type == 1 && r.Axis == 0 && !x;
        }

        internal static bool CanDrag(ZoneCapability value)
        {
            return value == ZoneCapability.ClickAndDrag || value == ZoneCapability.DragVertical ||
                value == ZoneCapability.DragHorizontal || value == ZoneCapability.DragFree;
        }

        internal int SourceOrder(TouchZone zone, bool drag)
        {
            var group = Group(zone.Drawable);
            for (int i = group.Count-1; i >= 0; i--)
            {
                var r = group[i].Rule;
                if (!Available(r)) continue;
                if (drag ? Axis(r, true) || Axis(r, false) :
                    r.Type == 2 || r.Type == 3 || r.Type == 6 || r.Type == 8 || r.Type == 9 || r.Type == 11 || r.Type == 15)
                    return r.SourceOrder ?? r.RuleId ?? 0;
            }
            return 0;
        }

        internal ZoneCapability GetCapability(TouchZone zone)
        {
            return GetStaticCapability(zone, false);
        }

        // Static capability reports the rule table's authority, so a hot zone can
        // be registered before its idle scene becomes current. Attach()/Refresh()
        // later hide it while the runtime gate blocks it.
        internal ZoneCapability GetStaticCapability(TouchZone zone)
        {
            return GetStaticCapability(zone, true);
        }

        private ZoneCapability GetStaticCapability(TouchZone zone, bool ignoreRuntimeState)
        {
            if (zone == null) return ZoneCapability.None;
            var group = Group(zone.Drawable);
            bool x = false, y = false, hold = false;
            bool click = group.Count == 0 && (!string.IsNullOrEmpty(zone.Click) || !string.IsNullOrEmpty(zone.Cue));
            if (group.Count == 0)
            {
                x = y = !string.IsNullOrEmpty(zone.Drag);
                if (!official && !zone.ManualClick && Events.Hold(zone) != null) hold = true;
                if (!official && Events.BoardCell(zone) >= 0) click = true;
                if (!official && Events.Movement(zone) != null) x = y = true;
                TouchSwitch sw;
                if (profile != null && profile.States != null && profile.States.Switches != null &&
                    zone.Drawable != null && profile.States.Switches.TryGetValue(zone.Drawable, out sw) && sw.DragAxis != 0)
                {
                    x = Math.Abs(sw.DragAxis) == 2 || sw.Horizontal != null;
                    y = Math.Abs(sw.DragAxis) == 1;
                    click = zone.Click != sw.Parameter;
                }
            }
            foreach (var s in group)
            {
                var r = s.Rule;
                if (!ignoreRuntimeState && !Available(r)) continue;
                x |= Axis(r, true); y |= Axis(r, false);
                if (r.Type == 13 && !string.IsNullOrEmpty(r.MoveInput))
                {
                    var input = group.Find(item => Cmp.Equals(item.Rule.Parameter, r.MoveInput));
                    if (input != null && (ignoreRuntimeState || Available(input.Rule)))
                    {
                        x |= Math.Abs(input.Rule.Axis) == 2;
                        y |= Math.Abs(input.Rule.Axis) == 1;
                    }
                }
                click |= r.Type == 2 || r.Type == 6 || r.Type == 9 || r.Type == 11 || r.Type == 15;
                hold |= r.Type == 3 || r.Type == 8;
            }
            if (zone.ManualClick) { click = !string.IsNullOrEmpty(zone.Click) || !string.IsNullOrEmpty(zone.Cue); hold = false; }
            if (zone.ManualDrag) x = y = !string.IsNullOrEmpty(zone.Drag);
            if (hold && !zone.ManualDrag && Events.Hold(zone) != null && Events.Hold(zone).ReleaseAction != null)
                return ZoneCapability.Hold;
            if (x || y) return click ? ZoneCapability.ClickAndDrag : x && y ? ZoneCapability.DragFree :
                x ? ZoneCapability.DragHorizontal : ZoneCapability.DragVertical;
            return hold ? ZoneCapability.Hold : click ? ZoneCapability.Click : ZoneCapability.None;
        }

        private void Refresh()
        {
            if (profile == null || !official) return;
            foreach (var z in profile.Zones)
                if (HasZone(z.Drawable)) z.Inactive = GetCapability(z) == ZoneCapability.None;
        }

        internal void Reset()
        {
            foreach (var t in tracks) t.Reset();
            foreach (var s in slots) { s.Held = s.Cooldown = s.LastDisplacement = 0; s.Fired = false; }
            pending = null; scheduled.Clear(); ready.Clear();
            idle = "idle"; enable = ignore = null; Refresh();
        }

        internal void Enter(string label)
        {
            clip = label;
            if (!official) return;
            bool change = CubismModel.IsIdle(label) && !Cmp.Equals(label, idle);
            if (change)
            {
                foreach (var s in slots) s.LastDisplacement = 0;
                idle = label;
                var gate = pending != null && Contains(pending.Next, idle) ? pending :
                    slots.Select(s => s.Rule).FirstOrDefault(r => Contains(r.Next, idle));
                enable = gate == null || idle == "idle" ? null : gate.Enable;
                ignore = gate == null || idle == "idle" ? null : gate.Ignore;
                scheduled.RemoveAll(x => x.Link != null);
                foreach (var t in linked.Values) t.Reset();
                foreach (var s in slots)
                {
                    var r = s.Rule;
                    if (Contains(r.RevertIdle, "1") || Contains(r.RevertIdle, idle)) ResetSlot(s);
                    if (r.IdleEnable != null) foreach (var g in r.IdleEnable) if (Cmp.Equals(g.Idle, idle)) enable = g.Actions;
                    if (r.IdleIgnore != null) foreach (var g in r.IdleIgnore) if (Cmp.Equals(g.Idle, idle)) ignore = g.Actions;
                    if (r.Relation104 != null && (pending == null || pending == r))
                        foreach (var link in r.Relation104)
                            if (Cmp.Equals(link.Idle, idle)) scheduled.Add(new Scheduled { Delay=link.Time, Link=link });
                }
                pending = null;
                live.ListenerEvent(3, idle);
            }
            foreach (var slot in slots)
            {
                var r = slot.Rule;
                if (r.RevertActionIndex == true && !CubismModel.IsIdle(label) && !Contains(r.Actions, label)) ResetSlot(slot);
                if (r.Type != 5 || slot.Main == null || r.ConstFit == null) continue;
                var fit = r.ConstFit.FirstOrDefault(x => Cmp.Equals(x.Idle, idle));
                if (fit == null || Contains(r.RemoveCom, clip)) slot.Main.Reset();
                else slot.Main.Set(fit.Target, ++serial, false);
            }
            Refresh();
        }

        private static void ResetSlot(RuleSlot s)
        {
            if (s.Main != null) s.Main.Reset();
            if (s.Horizontal != null) s.Horizontal.Reset();
            s.Held = 0; s.Fired = false;
        }

        internal void ApplyRange(LiveListener listener, float value)
        {
            if (listener.ApplyIdle == null) return;
            foreach (var range in listener.ApplyIdle)
                if (value >= range.Min && value < range.Max && !Cmp.Equals(idle, range.Idle))
                { ready.Enqueue(range.Idle); break; }
        }

        internal string TakeAction()
        {
            return ready.Count > 0 ? ready.Dequeue() : null;
        }

        internal bool DispatchingDown;

        internal bool OnPointerDown(TouchZone zone)
        {
            return zone != null && !zone.ManualClick && Group(zone.Drawable).Any(s => s.Rule.Type == 2 && s.Rule.Down == true && s.Cooldown <= 0 && Available(s.Rule));
        }

        internal bool Select(TouchZone zone, out string action)
        {
            action = null;
            if (!official || zone.ManualClick || !HasZone(zone.Drawable)) return false;
            AppliedClick = false;
            var group = Group(zone.Drawable);
            if (!DispatchingDown && group.Any(s => s.Rule.Type == 6 || s.Rule.Type == 9 || s.Rule.Type == 15)) return false;
            bool handled = false;
            string choice = null;
            foreach (var s in group)
            {
                var r = s.Rule;
                if (DispatchingDown && (r.Type != 2 || r.Down != true)) continue;
                if (s.Cooldown > 0 || !Available(r)) continue;
                if (r.Type == 11)
                {
                    float value;
                    if (r.HoldNum == null || r.HoldNum.Length != 2 || !live.TryReadParameter(r.Input ?? r.Parameter, out value) ||
                        value < r.HoldNum[0] || value >= r.HoldNum[1]) continue;
                }
                else if (r.Type != 2) continue;
                if (r.Actions != null && r.Actions.Length > 0)
                {
                    if (action != null) continue;
                    if (choice == null) choice = profile.ResolveClick(live, zone);
                    if (r.Type != 11 && !Contains(r.Actions, choice) && group.Any(x => (!DispatchingDown || x.Rule.Down == true) && Available(x.Rule) && Contains(x.Rule.Actions, choice))) continue;
                    // A focus exit back to the main waiting scene ignores the
                    // sub-scene whitelist that only lists in-scene targets.
                    bool home = IsHomeReturn(r);
                    action = Contains(r.Actions, choice) && (Allows(choice) || home && Cmp.Equals(choice, "idle")) ? choice :
                        r.Actions.FirstOrDefault(a => Allows(a) || home && Cmp.Equals(a, "idle"));
                    if (Contains(r.Actions, "idle") && r.Next != null && r.Next.Length == 1) action = r.Next[0];
                    if (action == null) continue;
                    if (!Events.Allows(action) && !(home && Cmp.Equals(action, "idle"))) { action = null; continue; }
                }
                Activate(s);
                handled = true;
            }
            AppliedClick = handled;
            return handled || group.All(x => x.Rule.Type != 3);
        }

        private void Activate(RuleSlot slot)
        {
            var r = slot.Rule;
            if (r.Next != null && r.Next.Length > 0) pending = r;
            slot.Cooldown = r.LimitTime;
            if (r.ClickCd != null)
                foreach (var id in r.ClickCd)
                    foreach (var other in Group(id)) other.Cooldown = r.LimitTime;
            if (r.ActiveList != null)
                foreach (var step in r.ActiveList) scheduled.Add(new Scheduled { Delay=step.Time, Action=step.Action });
            var t = slot.Main;
            if (r.Type == 2 && t != null && (r.Toggle ?? r.Target).HasValue)
            {
                float value = (r.Toggle ?? r.Target).Value;
                if (r.Toggle.HasValue)
                {
                    const float epsilon = 1e-3f;
                    float current = t.TargetValue;
                    float visible;
                    if (t.Owner == 0 && live.TryReadParameter(r.Parameter, out visible))
                    {
                        current = visible;
                        // Replacement tracks fade from the displayed pose. Additive
                        // and multiplicative tracks must not reapply the base value.
                        if ((r.Mode ?? 1) == 1) t.CurrentValue = visible;
                    }
                    if (Math.Abs(current - value) <= epsilon)
                    {
                        float other = t.Start;
                        var range = r.Range ?? r.Bounds;
                        if (Math.Abs(other - value) <= epsilon && range != null && range.Length >= 2)
                        {
                            float first = range[0], last = range[range.Length - 1];
                            other = Math.Abs(first - value) > Math.Abs(last - value) ? first : last;
                        }
                        value = other;
                    }
                }
                // An explicit selection of Start still owns the channel.
                t.Set(value, ++serial, false);
                if (!r.Toggle.HasValue && r.Revert > 0) t.Release();
            }
        }

        // The gesture is expressed in normalized canvas coordinates. The parameter
        // uses its signed pixel offset. Type 13 measures travelled distance, including
        // direction changes, separately from the clamped driving channel.
        internal bool Move(LiveRule rule, float dx, float dy, bool end, out string action)
        {
            action = null;
            var group = Group(rule.Id);
            var input = group.FirstOrDefault(s => s.Rule.Parameter == rule.MoveInput);
            var output = group.FirstOrDefault(s => s.Rule == rule);
            if (input == null || output == null || input.Main == null || output.Main == null) return false;
            float scale = Math.Min(1920f / live.Size.X, 1080f / live.Size.Y);
            Drag(profile.Zones.FirstOrDefault(z => Cmp.Equals(z.Drawable, rule.Id)),
                dx * live.Size.X * scale, -dy * live.Size.Y * scale, end);
            float extent = input.Rule.Range.Last() - input.Rule.Range[0];
            float displacement = (input.Rule.Axis == 1 ? -dy : dx) * extent / .22f;
            float amount = Math.Abs(displacement - output.LastDisplacement);
            output.LastDisplacement = end ? 0 : displacement;
            float value = Math.Max(rule.Range[0], Math.Min(rule.Range.Last(),
                output.Main.TargetValue + amount * rule.MoveRate));
            output.Main.Set(value, ++serial, false);
            output.Main.Settle(); // distance counters are discrete, never time-smoothed
            if (rule.MoveThreshold.HasValue && amount > 0 && value >= rule.MoveThreshold.Value * .9f)
            {
                output.LastDisplacement = 0;
                ResetSlot(input);
                ResetSlot(output);
                action = rule.Actions[0];
                Activate(output);
            }
            return true;
        }

        // End only live tracks, without evaluating a final movement threshold,
        // dispatching actions or advancing the scene on capture loss.
        internal void CancelDrag(TouchZone zone)
        {
            foreach (var slot in Group(zone.Drawable))
            {
                if (slot.Main != null && slot.Main.Dragging) slot.Main.Release();
                if (slot.Horizontal != null && slot.Horizontal.Dragging) slot.Horizontal.Release();
                slot.Held = slot.LastDisplacement = 0;
                slot.Fired = false;
            }
        }

        internal bool Drag(TouchZone zone, float dx, float dy, bool end)
        {
            if (!official || zone == null || zone.ManualDrag) return false;
            bool handled = false;
            foreach (var slot in Group(zone.Drawable))
            {
                var r = slot.Rule;
                if (!Available(r) || slot.Main == null || r.Type == 13) continue;
                bool x = Axis(r, true), y = Axis(r, false);
                if (r.OffsetX.GetValueOrDefault() != 0 && !IsValidOffset(r.OffsetX)) x = false;
                if (r.OffsetY.GetValueOrDefault() != 0 && !IsValidOffset(r.OffsetY)) y = false;
                if (!x && !y) continue;
                float ox = r.OffsetX.GetValueOrDefault() == 0 ? 250 : r.OffsetX.Value;
                float oy = r.OffsetY.GetValueOrDefault() == 0 ? 250 : r.OffsetY.Value;
                if (x && slot.Horizontal != null) slot.Horizontal.Drag(dx, ox, ++serial, end);
                if (y && (!x || slot.Horizontal != null || Math.Abs(dy / oy) >= Math.Abs(dx / ox)))
                    slot.Main.Drag(dy, oy, ++serial, end);
                else if (x) slot.Main.Drag(dx, ox, ++serial, end);
                if (end) { slot.Held = 0; slot.Fired = false; }
                handled = true;
            }
            return handled;
        }

        private static bool Reached(float value, float threshold)
        {
            return threshold < 0 ? value <= threshold : value >= threshold;
        }

        internal void AdvanceCooldowns(float dt)
        {
            foreach (var s in slots) if (s.Cooldown > 0) s.Cooldown -= dt;
        }

        internal void Step(float dt)
        {
            if (!official || dt < 0 || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            for (int i = scheduled.Count - 1; i >= 0; i--)
            {
                var item = scheduled[i];
                if ((item.Delay -= dt) > 0) continue;
                scheduled.RemoveAt(i);
                if (item.Link == null) { ready.Enqueue(item.Action); continue; }
                var link = item.Link;
                int index = live.ParameterIndex(link.Parameter);
                if (index < 0) continue;
                DragTrackState track;
                if (!linked.TryGetValue(index, out track))
                    linked[index] = track = Track(link.Parameter, new LiveRule());
                track.Rule.Mode = link.Mode;
                track.Set(link.Target, ++serial, false);
            }
            foreach (var t in tracks) t.Advance(dt);
            foreach (var s in slots)
            {
                var r = s.Rule;
                if ((r.Type != 1 && r.Type != 4) || s.Main == null || !s.Main.Dragging || s.Fired || s.Cooldown > 0 ||
                    r.HoldNum == null || r.HoldNum.Length == 0 || r.Actions == null || r.Actions.Length == 0) continue;
                if (!Reached(s.Main.TargetValue, r.HoldNum.Last()) ||
                    (r.Type == 4 && (s.Horizontal == null || !Reached(s.Horizontal.TargetValue, r.HoldNum[0]))))
                {
                    s.Held = 0;
                    continue;
                }
                if ((s.Held += dt) < r.HoldTime.GetValueOrDefault()) continue;
                Activate(s);
                s.Fired = true;
                ready.Enqueue(r.Actions[0]);
                if (r.HoldReset == true) ResetSlot(s);
                else
                {
                    s.Main.Release();
                    if (s.Horizontal != null) s.Horizontal.Release();
                }
            }
        }

        // The newest active replacement owns the base. Additive and multiplicative
        // tracks combine once per index in stable source order. Reset releases ownership.
        private struct Channel
        {
            internal long Owner;
            internal float Value, Sum, Product;
        }
        private readonly Dictionary<int,Channel> channels = new Dictionary<int,Channel>();
        internal void Write(int index, int mode, float value, long owner)
        {
            Channel c;
            if (!channels.TryGetValue(index, out c)) c.Product = 1;
            if (mode == 2) c.Sum += value;
            else if (mode == 3) c.Product *= value;
            else if (owner >= c.Owner) { c.Owner = owner; c.Value = value; }
            channels[index] = c;
        }

        internal unsafe void Compose(float* parameters)
        {
            foreach (var t in tracks)
                if (t.Index >= 0 && t.Owner != 0) Write(t.Index, t.Rule.Mode ?? 1, t.CurrentValue, t.Owner);
            foreach (var pair in channels)
            {
                var c = pair.Value;
                parameters[pair.Key] = ((c.Owner == 0 ? parameters[pair.Key] : c.Value) + c.Sum) * c.Product;
            }
            channels.Clear();
        }
    }
}
