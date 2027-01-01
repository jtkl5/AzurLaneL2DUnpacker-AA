using System;
using System.Collections.Generic;
using System.Linq;

namespace AzurLaneL2D
{
    // Preview-local state; never serialized into the interaction profile.
    internal sealed class InteractionSequence
    {
        private CubismModel model;
        private InteractionProfile profile;
        private LiveEntry entry;
        private string pose;
        private readonly Dictionary<string, int> stages = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, LiveRule> rules = new Dictionary<string, LiveRule>(StringComparer.OrdinalIgnoreCase);

        // Use the same validation for profile creation, catalog linking and execution.
        // A missing clip or a parameter-only rule with no matching channel must
        // leave the previous click/drag behavior available.
        internal static bool Supported(CubismModel live, LiveRule rule)
        {
            if (rule == null || rule.Sequence == null || rule.Sequence.Length == 0) return false;
            bool needsParameter = false;
            foreach (string step in rule.Sequence)
            {
                if (string.IsNullOrEmpty(step)) needsParameter = true;
                else if (InteractionProfile.Find(live, step).Length == 0) return false;
            }
            return !needsParameter || (rule.Relations != null && rule.Relations.Any(r =>
                r != null && !string.IsNullOrEmpty(r.Parameter) && live.HasParameter(r.Parameter) &&
                r.Values != null && r.Values.Length == rule.Sequence.Length));
        }

        internal static LiveRule Lookup(CubismModel live, string id)
        {
            var catalog = LiveCatalog.Get(live.Key);
            return catalog == null || catalog.Rules == null ? null : catalog.Rules.FirstOrDefault(r =>
                r != null && string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase) && Supported(live, r));
        }

        private bool Eligible(LiveRule rule)
        {
            var zone = profile.Zones.FirstOrDefault(z => string.Equals(z.Drawable, rule.Id, StringComparison.OrdinalIgnoreCase));
            return zone != null && !zone.ManualClick && !zone.ManualDrag &&
                (zone.AutoClick == null || zone.AutoClick == zone.Click) &&
                (zone.AutoDrag == null || zone.AutoDrag == zone.Drag) &&
                (profile.Removed == null || !profile.Removed.Contains(rule.Id, StringComparer.OrdinalIgnoreCase));
        }

        internal void Ensure(CubismModel live, InteractionProfile current, bool reset = false)
        {
            if (live == null || current == null) return;
            var catalog = LiveCatalog.Get(live.Key);
            bool rebuild = reset || live != model || current != profile || catalog != entry;
            model = live; profile = current; entry = catalog;
            if (rebuild) { stages.Clear(); rules.Clear(); pose = null; }
            var available = catalog == null ? null : catalog.Rules;
            foreach (var key in rules.Keys.ToArray())
                if (!Eligible(rules[key])) { rules.Remove(key); stages.Remove(key); rebuild = true; }
            if (rebuild) { live.ClearSequenceStages(); foreach (var pair in rules) live.SetSequenceStage(pair.Value, stages[pair.Key], true); }
            foreach (var rule in available ?? new LiveRule[0])
            {
                if (rule == null || string.IsNullOrEmpty(rule.Id) || rule.Sequence == null || rule.Sequence.Length == 0 ||
                    rules.ContainsKey(rule.Id) || !Eligible(rule) || !Supported(live, rule)) continue;
                rules[rule.Id] = rule;
                int start = Math.Max(0, live.SequencePose(rule));
                stages[rule.Id] = start;
                live.SetSequenceStage(rule, start, true);
            }
        }

        internal LiveRule Select(TouchZone zone, out string action)
        {
            action = null;
            LiveRule rule;
            if (zone == null || string.IsNullOrEmpty(zone.Drawable) || !rules.TryGetValue(zone.Drawable, out rule)) return null;
            string step = rule.Sequence[stages[rule.Id]];
            action = string.IsNullOrEmpty(step) ? "" : InteractionProfile.Find(model, step);
            if (!string.IsNullOrEmpty(step) && action.Length == 0) action = null;
            return rule;
        }

        internal void Played(string action)
        {
            bool enteredPose = CubismModel.IsIdle(action) && action != pose;
            if (enteredPose) pose = action;
            foreach (var rule in rules.Values)
            {
                if (rule.ResetActions != null && rule.ResetActions.Contains(action, StringComparer.OrdinalIgnoreCase))
                { stages[rule.Id] = 0; model.SetSequenceStage(rule, 0, true); }
                else if (enteredPose)
                {
                    int index = model.SequencePose(rule);
                    if (index >= 0) { stages[rule.Id] = index; model.SetSequenceStage(rule, index, true); }
                }
            }
        }

        internal int Advance(LiveRule rule, string action)
        {
            if (rule.ResetActions != null && rule.ResetActions.Contains(action, StringComparer.OrdinalIgnoreCase)) return 0;
            int next = (stages[rule.Id] + 1) % rule.Sequence.Length;
            stages[rule.Id] = next;
            model.SetSequenceStage(rule, next, false);
            return next;
        }
    }
}
