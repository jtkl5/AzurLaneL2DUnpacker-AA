using System;
using System.Collections.Generic;
using System.Linq;

namespace AzurLaneL2D
{
    internal sealed class LiveListenerChange
    {
        public int Operation { get; set; }
        public string[] Names { get; set; }
        public float Value { get; set; }
        public int Index { get; set; }
    }

    internal sealed class LiveListener
    {
        public int Type { get; set; }
        public LiveApplyRange[] ApplyIdle { get; set; }
        public LiveListenerChange[] Changes { get; set; }
        public float? Start { get; set; }
        public int? Mode { get; set; }
        public float? Smooth { get; set; }
        public int? DragDirect { get; set; }
        public bool? RangeAbs { get; set; }
        public bool ResetOnIdleChange { get; set; }
    }

    // Each linked preview owns one board. Result clips are outcomes, never cell bindings.
    internal sealed class InteractionBoard
    {
        private LiveRule[] cells;
        private string win, loss;
        private readonly int[] marks = new int[9];
        private static readonly int[,] lines = {
            {0,1,2}, {3,4,5}, {6,7,8}, {0,3,6}, {1,4,7}, {2,5,8}, {0,4,8}, {2,4,6}
        };

        internal static InteractionBoard Link(CubismModel live, LiveRule[] rules)
        {
            if (rules == null) return null;
            var cells = rules.Where(r => r != null && r.Type == 15).OrderBy(r => r.Cell).ToArray();
            if (cells.Length != 9 || cells.Where((r, i) => r.Cell != i+1 ||
                !live.HasDrawable(r.Id) || !live.HasParameter(r.Parameter)).Any() ||
                cells.Select(r => r.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 9 ||
                cells.Select(r => r.Parameter).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 9) return null;
            var result = new InteractionBoard { cells = cells };
            foreach (var rule in rules.Where(r => r != null && r.Type == 16 && r.Win.HasValue &&
                r.Actions != null && r.Actions.Length == 1))
            {
                string clip = InteractionProfile.Find(live, rule.Actions[0]);
                if (rule.Win.Value) result.win = clip;
                else result.loss = clip;
            }
            return string.IsNullOrEmpty(result.win) || string.IsNullOrEmpty(result.loss) ? null : result;
        }

        internal int Index(string id)
        {
            return Array.FindIndex(cells, r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        internal void Reset() { Array.Clear(marks, 0, marks.Length); }

        internal void Apply(CubismModel live)
        {
            for (int i = 0; i < marks.Length; i++)
                if (marks[i] != 0) live.SetBoardMark(cells[i].Parameter, marks[i]);
        }

        private bool Won(int mark)
        {
            for (int i = 0; i < lines.GetLength(0); i++)
                if (marks[lines[i,0]] == mark && marks[lines[i,1]] == mark && marks[lines[i,2]] == mark)
                    return true;
            return false;
        }

        internal string Move(int index, out string message)
        {
            if (marks[index] != 0) { message = "此处已有棋子"; return null; }
            marks[index] = 1;
            if (Won(1)) { message = "你赢了"; return win; }
            int open = Array.IndexOf(marks, 0);
            if (open < 0) { Reset(); message = "平局，请重新落子"; return null; }
            // Simple deterministic preview opponent. Finish a line if possible,
            // otherwise take the center or the first free cell.
            for (int i = 0; i < marks.Length; i++)
            {
                if (marks[i] != 0) continue;
                marks[i] = -1;
                if (Won(-1)) { message = "对方获胜"; return loss; }
                marks[i] = 0;
            }
            marks[marks[4] == 0 ? 4 : open] = -1;
            message = "请继续落子";
            return null;
        }
    }

    // Preview-local events. Lua event 1 is action play; event 2 is a drawable
    // click that applied its rule. Listener rules may have no drawable at all.
    internal sealed class InteractionEvents
    {
        private CubismModel model;
        private InteractionProfile profile;
        private LiveEntry entry;
        private readonly Dictionary<LiveRule, float> cooldowns = new Dictionary<LiveRule, float>();

        private bool Automatic(TouchZone zone)
        {
            return zone != null && !string.IsNullOrEmpty(zone.Drawable) && !zone.ManualClick &&
                !zone.Inactive && (zone.AutoClick == null || zone.AutoClick == zone.Click) &&
                (profile.Removed == null || !profile.Removed.Contains(zone.Drawable, StringComparer.OrdinalIgnoreCase));
        }

        internal int BoardCell(TouchZone zone)
        {
            var board = profile == null || profile.States == null ? null : profile.States.Board;
            return board != null && Automatic(zone) ? board.Index(zone.Drawable) : -1;
        }

        internal LiveRule Hold(TouchZone zone)
        {
            if (entry == null || entry.Rules == null || !Automatic(zone)) return null;
            return entry.Rules.FirstOrDefault(r => r != null && r.Type == 3 &&
                string.Equals(zone.Drawable, r.Id, StringComparison.OrdinalIgnoreCase) &&
                r.HoldActions != null && r.HoldSeconds != null && r.HoldActions.Length > 0 &&
                r.HoldActions.Length == r.HoldSeconds.Length &&
                (r.ReleaseAction == null || InteractionProfile.Find(model, r.ReleaseAction).Length > 0));
        }

        internal LiveRule Charge(TouchZone zone)
        {
            if (entry == null || entry.Rules == null || !Automatic(zone)) return null;
            return entry.Rules.FirstOrDefault(r => r != null && r.Type == 8 &&
                string.Equals(zone.Drawable, r.Id, StringComparison.OrdinalIgnoreCase) &&
                r.ChargeSeconds > 0 && !float.IsInfinity(r.ChargeSeconds) &&
                r.Range != null && r.Range.Length > 1 && model.HasParameter(r.Parameter));
        }

        internal bool Allows(string action)
        {
            if (string.IsNullOrEmpty(action)) return true;
            if (entry != null && entry.Limits != null)
                foreach (var limit in entry.Limits)
                {
                    float value;
                    if (limit != null && limit.Blocked != null && limit.Blocked.Contains(action, StringComparer.OrdinalIgnoreCase) &&
                        model.TryReadParameter(limit.Parameter, out value) && value > limit.Minimum && value <= limit.Maximum)
                        return false;
                }
            return model == null || model.Engine.Allows(action);
        }

        internal LiveRule Movement(TouchZone zone)
        {
            if (entry == null || entry.Rules == null || zone == null || zone.ManualDrag || zone.Inactive ||
                string.IsNullOrEmpty(zone.Drawable)) return null;
            return entry.Rules.FirstOrDefault(r => r != null && r.Type == 13 && r.MoveRate > 0 &&
                string.Equals(r.Id, zone.Drawable, StringComparison.OrdinalIgnoreCase) &&
                model.HasParameter(r.MoveInput) && model.HasParameter(r.Parameter) &&
                entry.Rules.Any(input => input != null && input.Id == r.Id && input.Parameter == r.MoveInput &&
                    input.Axis != 0 && input.Range != null && input.Range.Length >= 2) &&
                r.Range != null && r.Range.Length >= 2 &&
                (!r.MoveThreshold.HasValue || (r.Actions != null && r.Actions.Length == 1 &&
                    InteractionProfile.Find(model,r.Actions[0]).Length > 0)));
        }

        internal bool Move(LiveRule rule, float dx, float dy, bool finished, out string action)
        {
            action = null;
            if (model.Snapshot.Source == "official") return model.Engine.Move(rule, dx, dy, finished, out action);
            var input = entry.Rules.FirstOrDefault(r => r != null && r.Id == rule.Id && r.Parameter == rule.MoveInput &&
                r.Axis != 0 && r.Range != null && r.Range.Length >= 2);
            if (input == null) return false;
            if (model.AccumulateMovement(input, rule, (input.Axis == 1 ? -dy : dx) / .22f, finished))
                action = rule.Actions[0];
            return true;
        }

        private LiveRule pending;
        internal void BeginClip(string name, string idle)
        {
            pending = null;
            if (entry == null || entry.Rules == null || string.IsNullOrEmpty(name)) return;
            pending = entry.Rules.FirstOrDefault(r => r != null && r.Type == 10 && r.AtClip == name && r.AtIdle == idle &&
                r.AtFraction > 0 && r.AtFraction <= 1 && model.HasParameter(r.Parameter) &&
                Automatic(profile.Zones.FirstOrDefault(z => z.Drawable == r.Id)));
        }

        internal void CheckClip(double fraction)
        {
            if (pending == null || fraction < pending.AtFraction) return;
            model.SetTimedParameter(pending);
            pending = null;
        }

        internal bool IsConditional(TouchZone zone)
        {
            return entry != null && entry.Rules != null && Automatic(zone) && entry.Rules.Any(r =>
                r != null && r.Type == 9 && r.GateValue.HasValue && model.HasParameter(r.GateParameter) &&
                string.Equals(r.Id, zone.Drawable, StringComparison.OrdinalIgnoreCase));
        }

        // Null means no usable condition. Empty means a valid condition did
        // not match, so the generic numbered clip must not bypass the gate.
        internal string ConditionalClick(TouchZone zone)
        {
            if (entry == null || entry.Rules == null || !Automatic(zone)) return null;
            var gates = entry.Rules.Where(r => r != null && r.Type == 9 && r.GateValue.HasValue &&
                string.Equals(r.Id, zone.Drawable, StringComparison.OrdinalIgnoreCase) &&
                r.Actions != null && r.Actions.Length == 1).ToArray();
            if (gates.Length == 0) return null;
            float value;
            string parameter = gates[0].GateParameter;
            if (gates.Any(r => r.GateParameter != parameter) || !model.TryReadParameter(parameter, out value)) return null;
            // A separate click listener on this drawable can be the counter
            // itself. Count the tap even before the action becomes available.
            bool counted = model.HasClickCounter(parameter, zone.Drawable);
            if (counted)
            {
                Applied(zone);
                value = model.CounterTarget(parameter, value);
            }
            foreach (var gate in gates)
                if (Math.Abs(value - gate.GateValue.Value) <= .050001f)
                {
                    string action = InteractionProfile.Find(model, gate.Actions[0]);
                    if (action.Length > 0 && !Allows(action)) continue;
                    if (action.Length > 0 && !counted) Applied(zone);
                    return action;
                }
            return "";
        }

        private LiveRule Source(TouchZone zone)
        {
            if (entry == null || entry.Rules == null || !Automatic(zone)) return null;
            return entry.Rules.FirstOrDefault(r => r != null &&
                string.Equals(r.Id, zone.Drawable, StringComparison.OrdinalIgnoreCase) &&
                (r.Type == 2 || r.Type == 6 || r.Type == 9 || r.Type == 11));
        }

        internal void Ensure(CubismModel live, InteractionProfile current, bool reset = false)
        {
            var catalog = live == null ? null : live.RuleEntry;
            bool rebuild = reset || model != live || profile != current || entry != catalog;
            if (rebuild)
            {
                cooldowns.Clear();
                pending = null;
                if (model != null) model.ClearListenerValues();
            }
            model = live; profile = current; entry = catalog;
            if (model == null || profile == null) return;
            if (rebuild) live.Engine.Attach(current);
            model.Board = profile.States == null ? null : profile.States.Board;
            if (rebuild && model.Board != null) model.Board.Reset();
            var listeners = new List<LiveRule>();
            foreach (var rule in entry == null || entry.Rules == null ? new LiveRule[0] : entry.Rules)
            {
                if (rule == null || rule.Listener == null || !live.HasParameter(rule.Parameter)) continue;
                if (rule.Listener.Type != 1 && rule.Listener.Type != 2 && rule.Listener.Type != 3) continue;
                // An empty drawable is a global listener, never a hit target.
                if (!string.IsNullOrEmpty(rule.Id))
                {
                    var zone = profile.Zones.FirstOrDefault(z => string.Equals(z.Drawable, rule.Id, StringComparison.OrdinalIgnoreCase));
                    // A listener-only drawable has no pointer capability of its own.
                    if (zone != null && zone.ManualClick || profile.Removed != null &&
                        profile.Removed.Contains(rule.Id, StringComparer.OrdinalIgnoreCase)) continue;
                }
                listeners.Add(rule);
            }
            live.ConfigureListeners(listeners);
        }

        internal void Advance(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0) return;
            if (model != null) model.Engine.AdvanceCooldowns(seconds);
            foreach (var key in cooldowns.Keys.ToArray()) cooldowns[key] = Math.Max(0, cooldowns[key] - seconds);
        }

        internal bool CanTrigger(TouchZone zone)
        {
            var rule = Source(zone);
            if (rule != null && model.Snapshot.Source == "official" && rule.Type == 2) return true;
            // Ordered type-6 sequences retain their established click behavior.
            if (rule == null || rule.Type == 6 || !(rule.LimitTime > 0)) return true;
            float remaining;
            return !cooldowns.TryGetValue(rule, out remaining) || remaining <= 0;
        }

        internal void Played(string action)
        {
            if (model == null || string.IsNullOrEmpty(action)) return;
            foreach (var rule in entry == null || entry.Rules == null ? new LiveRule[0] : entry.Rules)
                if (rule != null && rule.Type != 6 && rule.LimitTime > 0 && !float.IsInfinity(rule.LimitTime))
                    cooldowns[rule] = Math.Min(.2f, rule.LimitTime);
            model.ListenerEvent(1, action);
        }

        internal void Applied(TouchZone zone)
        {
            var rule = Source(zone);
            if (rule == null)
            {
                if (model != null && Automatic(zone)) model.ListenerEvent(2, zone.Drawable);
                return;
            }
            if (rule.Type != 6 && rule.LimitTime > 0 && !float.IsInfinity(rule.LimitTime)) cooldowns[rule] = rule.LimitTime;
            model.ListenerEvent(2, zone.Drawable);
        }
    }
}
