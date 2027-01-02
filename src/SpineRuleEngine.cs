using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Globalization;

namespace AzurLaneL2D
{
    internal sealed class SpineTriggerResult
    {
        internal string Action, NextIdle, SkinChange, VoiceEvent, Notice;
        internal bool IsListSequence, VoiceOnly;
    }

    internal sealed class SpineRuleEngine
    {
        private sealed class Route
        {
            internal string Id, Hit, From, Action, To, Change;
            internal string[] Skins, Events;
            internal bool Dual;
        }

        private readonly PreviewModel model;
        private readonly SpineSkinEntry entry;
        private readonly string defaultSkin;
        private readonly HashSet<string> labels;
        private readonly List<Route> routes = new List<Route>();
        private readonly Queue<string> listQueue = new Queue<string>();
        private readonly Random random = new Random();
        private InteractionProfile profile;
        private string playingAction;
        internal readonly string Key;
        internal bool HasOfficialRules { get; private set; }
        internal string HomeIdle { get; private set; }
        internal string CurrentIdle { get; private set; }
        internal string CurrentSkin { get { return model.ActiveSkinName; } }

        internal SpineRuleEngine(PreviewModel model, string key)
        {
            this.model = model;
            Key = key;
            defaultSkin = CurrentSkin;
            labels = new HashSet<string>(model.Clips.Select(c => c.Label));
            CurrentIdle = HomeIdle = labels.Contains("normal") ? "normal" :
                model.Clips.Count == 0 ? "" : model.Clips[0].Label;
            entry = SpineCatalog.Get(key);
            if (entry != null)
            {
                foreach (var rule in entry.Rules) Expand(rule);
                if (entry.DragType == 3 && entry.ListActions.Length > 0 && entry.ListActions.All(labels.Contains))
                    foreach (string hit in entry.HitAreas)
                        Add(hit, HomeIdle, entry.ListActions[0], HomeIdle, true);
                HasOfficialRules = routes.Count > 0;
            }
            if (entry == null && labels.Contains("drag") && labels.Contains("ex"))
            {
                Add("drag", HomeIdle, "drag", "ex", true);
                Add("drag", "ex", labels.Contains("drag_ex") ? "drag_ex" : "drag", HomeIdle, true);
            }
            if (!HasOfficialRules)
                foreach (string hit in new[] { "touch_head", "touch_body", "touch_special" })
                    if (labels.Contains(hit) && labels.Contains(hit + "_normal") && labels.Contains(hit + "_2"))
                    {
                        Add(hit, HomeIdle, hit, hit + "_normal", false);
                        Add(hit, hit + "_normal", hit + "_2", HomeIdle, false);
                    }
        }

        private static string Id(string hit)
        {
            switch (hit)
            {
                case "touch_head": return "TouchHead";
                case "touch_body": return "TouchBody";
                case "touch_special": case "touch_special_2": case "touch_special_back": return "TouchSpecial";
                default: return "SpineHit:" + hit;
            }
        }

        private static string Title(string hit)
        {
            switch (hit)
            {
                case "drag": case "drag_ex": return "状态切换";
                case "detail": return "细节互动";
                case "touch_feeling_5": return "好感互动";
                case "touch_random_voice": return "随机互动";
                default: return "互动 " + hit.Replace("touch_", "");
            }
        }

        private void Add(string hit, string from, string action, string to, bool dual, SpineRule rule = null)
        {
            if (string.IsNullOrEmpty(hit) || (action != null && !labels.Contains(action)) ||
                (rule != null && !string.IsNullOrEmpty(rule.SkinChange) && !model.HasSkin(rule.SkinChange)) ||
                (!string.IsNullOrEmpty(from) && !labels.Contains(from)) ||
                (!string.IsNullOrEmpty(to) && !labels.Contains(to))) return;
            routes.Add(new Route { Id = Id(hit), Hit = hit, From = from, Action = action, To = to, Dual = dual,
                Skins = rule == null ? new string[0] : rule.Skin, Change = rule == null ? null : rule.SkinChange,
                Events = rule == null ? new string[0] : rule.Events });
        }

        // Expand parallel arrays before filtering unavailable clips. Otherwise
        // removing one action would shift all subsequent destinations.
        private void Expand(SpineRule rule)
        {
            string hit = rule.Hit;
            if (string.IsNullOrEmpty(hit) && entry.HitAreas.Length == 1) hit = entry.HitAreas[0];
            if (string.IsNullOrEmpty(hit) && entry.HitAreas.Contains("drag") &&
                rule.Actions.Any(a => a.StartsWith("drag", StringComparison.Ordinal))) hit = "drag";
            // A pure skin or idle command has no transition clip. Never
            // substitute a direct jump for a named but unavailable animation.
            if (rule.Actions.Length == 0 && (rule.ChangeIdles.Length == 1 || !string.IsNullOrEmpty(rule.SkinChange)))
            {
                foreach (string from in rule.Idles.DefaultIfEmpty(""))
                    Add(hit, from, null, rule.ChangeIdles.FirstOrDefault(), !rule.Click, rule);
                return;
            }
            int count = Math.Max(rule.Actions.Length, rule.ChangeIdles.Length);
            for (int i = 0; i < count && rule.Actions.Length > 0; i++)
            {
                string action = rule.Actions[i % rule.Actions.Length];
                string to = rule.ChangeIdles.Length == 0 ? null : rule.ChangeIdles[i % rule.ChangeIdles.Length];
                var sources = rule.Idles.Length == count ? new[] { rule.Idles[i] } : rule.Idles;
                foreach (string from in sources.DefaultIfEmpty(""))
                    Add(hit, from, action, to, !rule.Click || (to != from && !string.IsNullOrEmpty(to) &&
                        (hit == "drag" || hit == "drag_ex" || action.StartsWith("drag", StringComparison.Ordinal))), rule);
            }
        }

        internal bool IsKnownIdle(string label)
        {
            return label == HomeIdle || label == "ex" || label == "normal2" || label == "stand" ||
                label.EndsWith("_normal", StringComparison.OrdinalIgnoreCase) ||
                routes.Any(r => r.From == label || r.To == label);
        }

        internal void Reset()
        {
            listQueue.Clear();
            playingAction = null;
            if (CurrentSkin != defaultSkin) model.SetSkin(defaultSkin);
            CurrentIdle = HomeIdle;
            RefreshZones();
        }

        internal void EnterIdle(string label)
        {
            if (!labels.Contains(label)) return;
            listQueue.Clear();
            playingAction = null;
            CurrentIdle = label;
            var incoming = routes.FirstOrDefault(r => r.To == label && r.From != label);
            if (incoming != null && incoming.From != incoming.To && !string.IsNullOrEmpty(incoming.Change) && CurrentSkin != incoming.Change)
                model.SetSkin(incoming.Change);
            RefreshZones();
        }

        internal void BeginAction(string label)
        {
            playingAction = label;
            RefreshZones();
        }

        internal bool Blocked(string action)
        {
            if (entry == null) return false;
            var gate = entry.ActionEnable.FirstOrDefault(g => g.Name == playingAction) ??
                entry.ActionEnable.FirstOrDefault(g => g.Name == CurrentIdle);
            return gate != null && gate.Ignore.Contains(action);
        }

        private IEnumerable<Route> Matches(string id)
        {
            return routes.Where(r => r.Id == id && (string.IsNullOrEmpty(r.From) || r.From == CurrentIdle) &&
                (r.Skins.Length == 0 || r.Skins.Contains(CurrentSkin)) && !Blocked(r.Action) && !Blocked(r.Hit));
        }

        internal string MetaHit(string id)
        {
            if (id.StartsWith("SpineHit:", StringComparison.Ordinal)) return id.Substring(9);
            if (id != "TouchSpecial") return BodyAction(id);
            var route = Matches(id).FirstOrDefault();
            return route == null ? BodyAction(id) : route.Hit;
        }

        internal void PopulateZones(InteractionProfile target)
        {
            var box = RectangleF.Empty;
            foreach (var zone in target.Zones)
            {
                RectangleF part;
                if (model.TryTouchBounds(zone.Drawable, out part))
                    box = box.IsEmpty ? part : RectangleF.Union(box, part);
            }
            bool relative = box.IsEmpty;
            if (relative) box = new RectangleF(.27f, .2f, .46f, .6f);
            int index = 0;
            foreach (var group in routes.GroupBy(r => r.Id))
            {
                if (!group.Key.StartsWith("SpineHit:", StringComparison.Ordinal)) continue;
                var r = group.First();
                var zone = new TouchZone { Name = Title(r.Hit), Drawable = group.Key, Click = r.Action, Drag = "", Cue = "" };
                float x = (index % 2 == 0 ? box.Right + .055f : box.Left - .055f);
                float y = box.Top + box.Height * .58f + ((index / 2 + 1) / 2) * (index / 2 % 2 == 1 ? -.11f : .11f);
                zone.FrameRelative = relative;
                zone.SetBounds(new RectangleF(Math.Max(.01f, Math.Min(.91f, x - .04f)),
                    Math.Max(.01f, Math.Min(.91f, y - .04f)), .08f, .08f));
                target.Zones.Add(zone);
                index++;
            }
        }

        internal void Attach(InteractionProfile target)
        {
            profile = target;
            RefreshZones();
        }

        internal void RefreshZones()
        {
            if (profile == null) return;
            foreach (var zone in profile.Zones)
                if (!string.IsNullOrEmpty(zone.Drawable)) zone.Inactive = GetCapability(zone) == ZoneCapability.None;
        }

        internal ZoneCapability GetCapability(TouchZone zone)
        {
            if (zone == null) return ZoneCapability.None;
            var id = zone.Drawable ?? "";
            var route = Matches(id).FirstOrDefault();
            bool bound = id.StartsWith("SpineHit:", StringComparison.Ordinal) || routes.Any(r => r.Id == id);
            bool click = zone.ManualClick || !bound
                ? (!string.IsNullOrEmpty(zone.Click) && !Blocked(zone.Click) &&
                    (zone.ManualClick || !Blocked(BodyAction(id)))) || !string.IsNullOrEmpty(zone.Cue)
                : route != null;
            // A model with only an idle can still respond through its body voice cues.
            if (!bound && !zone.ManualClick && BodyAction(id).Length != 0)
                click = !Blocked(BodyAction(id)) && !Blocked(zone.Click);
            bool drag = zone.ManualDrag ? !string.IsNullOrEmpty(zone.Drag) && !Blocked(zone.Drag) :
                route != null && Matches(id).Any(r => r.Dual);
            if (CurrentIdle != HomeIdle && BodyAction(id) != "" && !Blocked(BodyAction(id))) click = true;
            if (drag) return click ? ZoneCapability.ClickAndDrag : ZoneCapability.DragFree;
            return click ? ZoneCapability.Click : ZoneCapability.None;
        }

        private static string BodyAction(string id)
        {
            return id == "TouchHead" ? "touch_head" : id == "TouchBody" ? "touch_body" :
                id == "TouchSpecial" ? "touch_special" : "";
        }

        internal bool IsBodyActionAllowedInCurrentIdle(string drawable, string action)
        {
            return !Blocked(action) && (CurrentIdle == HomeIdle ||
                Matches(drawable).Any(r => r.From == CurrentIdle) ||
                (labels.Contains(action + "_" + CurrentIdle) && !Blocked(action + "_" + CurrentIdle)));
        }

        internal bool TryTrigger(TouchZone zone, bool isDrag, out SpineTriggerResult result)
        {
            result = null;
            if (zone == null || zone.Inactive) return false;
            string body = BodyAction(zone.Drawable);
            bool alternate = body != "" && CurrentIdle != HomeIdle;
            if (!alternate && (isDrag ? zone.ManualDrag : zone.ManualClick)) return false;
            var choices = Matches(zone.Drawable).Where(r => (!isDrag || r.Dual) &&
                (!alternate || r.From == CurrentIdle)).ToArray();
            if (alternate && choices.Length == 0)
            {
                bool allowed = !isDrag && IsBodyActionAllowedInCurrentIdle(zone.Drawable, body);
                result = new SpineTriggerResult { VoiceOnly = !allowed, NextIdle = CurrentIdle,
                    Action = allowed ? body + "_" + CurrentIdle : null,
                    VoiceEvent = VoiceSource.Field(body) };
                return true;
            }
            if (choices.Length == 0) return false;
            var route = choices[random.Next(choices.Length)];
            listQueue.Clear();
            bool list = HasOfficialRules && entry.DragType == 3;
            if (list)
                foreach (string action in entry.ListActions.Skip(1)) listQueue.Enqueue(action);
            string next = string.IsNullOrEmpty(route.To) ? CurrentIdle : route.To;
            result = new SpineTriggerResult { Action = route.Action, NextIdle = next, SkinChange = route.Change,
                VoiceEvent = route.Events.Length == 0 ? null : route.Events[random.Next(route.Events.Length)],
                IsListSequence = list, Notice = next == "ex" ? "切换至 EX 待机 · 点击或滑动可返回常态" : "" };
            return true;
        }

        internal void CancelSequence() { listQueue.Clear(); }

        internal string NextAction()
        {
            return listQueue.Count == 0 ? null : listQueue.Dequeue();
        }

        internal string MapExpression(string label)
        {
            int value;
            if (entry == null || !int.TryParse(label, NumberStyles.None, CultureInfo.InvariantCulture, out value)) return label;
            var offset = entry.MultipleFace.Offsets.FirstOrDefault(o => o.Idle == CurrentIdle);
            if (offset == null) return label;
            string mapped = (value + offset.Offset).ToString(CultureInfo.InvariantCulture);
            return labels.Contains(mapped) ? mapped : label;
        }
    }
}
