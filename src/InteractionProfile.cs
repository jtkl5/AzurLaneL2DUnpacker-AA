using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace AzurLaneL2D
{
    internal sealed class TouchZone
    {
        private SpineAnchor spineAnchor;
        // Runtime state only. The saved profile contains all stages.
        internal bool Inactive;
        internal bool FrameRelative;
        internal bool UsesSpineMeta;
        internal string[] ActiveIn;
        internal bool SceneBound { get { return ActiveIn != null && !string.IsNullOrEmpty(Drawable); } }
        public string Name { get; set; }
        public string ZoneId { get; set; }
        public string Drawable { get; set; }
        [ScriptIgnore]
        public bool RequireVisible { get; set; }
        public string Click { get; set; }
        public string Drag { get; set; }
        public string Cue { get; set; }
        public bool ManualClick { get; set; }
        public bool ManualDrag { get; set; }
        public string AutoClick { get; set; }
        public string AutoDrag { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
        // Model-space offsets, independent of window size, zoom and DPI. A
        // custom marker can borrow a position without borrowing any actions.
        public float OffsetX { get; set; }
        public float OffsetY { get; set; }
        public string FollowDrawable { get; set; }
        internal TouchZone FollowZone;

        public bool IsDrag()
        {
            return !string.IsNullOrEmpty(Drawable) && Drawable.StartsWith("TouchDrag", StringComparison.OrdinalIgnoreCase);
        }

        internal bool IsIdleButton()
        {
            return !string.IsNullOrEmpty(Drawable) && Drawable.StartsWith("TouchIdle", StringComparison.OrdinalIgnoreCase);
        }

        public override string ToString() { return Name; }

        public void SetBounds(RectangleF rect)
        {
            X = rect.X;
            Y = rect.Y;
            Width = rect.Width;
            Height = rect.Height;
        }

        public RectangleF Bounds(PreviewModel model)
        {
            if (FollowZone != null && FollowZone.Inactive) return RectangleF.Empty;
            var source = FollowZone ?? this;
            var rect = source.SourceBounds(model);
            if (!rect.IsEmpty && !string.IsNullOrEmpty(source.Drawable))
            {
                rect.Offset(OffsetX, OffsetY);
                if (FollowZone != null)
                    rect = new RectangleF(rect.X + (rect.Width - Width)/2, rect.Y + (rect.Height - Height)/2, Width, Height);
            }
            return rect;
        }

        internal RectangleF CenteredBox(PreviewModel model, PointF target)
        {
            var box = Bounds(model);
            if (box.Width <= 0 || box.Height <= 0) return RectangleF.Empty;
            box.X = Math.Max(0, Math.Min(1 - box.Width, target.X - box.Width / 2));
            box.Y = Math.Max(0, Math.Min(1 - box.Height, target.Y - box.Height / 2));
            return box;
        }

        internal bool MoveCenter(PreviewModel model, PointF targetCenter, TouchZone follow)
        {
            var box = CenteredBox(model, targetCenter);
            return !box.IsEmpty && Reposition(model, box, follow);
        }

        internal bool Reposition(PreviewModel model, RectangleF box, TouchZone follow)
        {
            if (Inactive) return false;
            bool custom = string.IsNullOrEmpty(Drawable);
            var source = custom ? follow : this;
            RectangleF rect = source == null ? box : source.SourceBounds(model);
            if (rect.IsEmpty) return false;
            // Always measure from the unedited pose, including on repeated
            // edits. The original box is also needed by unnamed Spine slots.
            OffsetX = box.X + box.Width * .5f - (rect.X + rect.Width * .5f);
            OffsetY = box.Y + box.Height * .5f - (rect.Y + rect.Height * .5f);
            if (custom)
            {
                SetBounds(box);
                FollowZone = follow;
                FollowDrawable = follow == null ? null : follow.Drawable;
            }
            return true;
        }

        private RectangleF FollowSpine(PreviewModel model, RectangleF rect)
        {
            if (spineAnchor == null || !spineAnchor.Matches(model, rect))
                spineAnchor = new SpineAnchor(model, rect);
            return spineAnchor.Follow();
        }

        private RectangleF SourceBounds(PreviewModel model)
        {
            RectangleF rect;
            UsesSpineMeta = false;
            if (model.SpineEngine != null && !string.IsNullOrEmpty(Drawable) &&
                model.TryMetaHotspotBounds(model.SpineEngine.MetaHit(Drawable), out rect))
            {
                UsesSpineMeta = true;
                return FollowSpine(model, rect);
            }
            if (model.SpineEngine != null && Drawable != null && Drawable.StartsWith("SpineHit:", StringComparison.Ordinal))
            {
                var frame = FrameRelative ? RectangleF.Intersect(model.TouchFrame, new RectangleF(0, 0, 1, 1)) :
                    new RectangleF(0, 0, 1, 1);
                rect = new RectangleF(frame.X + frame.Width * X, frame.Y + frame.Height * Y,
                    frame.Width * Width, frame.Height * Height);
                return FollowSpine(model, rect);
            }
            if (SceneBound)
            {
                var current = model as CubismModel;
                // A hidden mesh can retain non-zero geometry from another scene.
                // Never fall back to its saved rectangle when the control is inactive.
                if (current == null || !ActiveIn.Contains(current.SelectedLabel, StringComparer.OrdinalIgnoreCase) ||
                    !HitDetection.TryDrawableBounds(model, Drawable, out rect, true)) return RectangleF.Empty;
                return rect;
            }
            if (!string.IsNullOrEmpty(Drawable) && HitDetection.TryDrawableBounds(model, Drawable, out rect, RequireVisible))
                return rect;
            var live = model as CubismModel;
            if (live != null && live.HasDrawable(Drawable)) return RectangleF.Empty;
            if (IsDrag() || IsIdleButton())
                return RectangleF.Empty;
            if (live == null && (Drawable == "TouchHead" || Drawable == "TouchBody" || Drawable == "TouchSpecial"))
            {
                if (model.TryTouchBounds(Drawable, out rect)) return rect;
                var frame = RectangleF.Intersect(model.TouchFrame, new RectangleF(0, 0, 1, 1));
                rect = new RectangleF(frame.X + X * frame.Width, frame.Y + Y * frame.Height,
                    Width * frame.Width, Height * frame.Height);
                if (!(model is SpineModel || model is LayeredPainting)) return rect;
                return FollowSpine(model, rect);
            }
            return new RectangleF(X, Y, Width, Height);
        }

        public PointF? Center(PreviewModel model)
        {
            if (Inactive) return null;
            RectangleF rect = Bounds(model);
            // Only the framing/editor hint is canvas-relative. A parked
            // drawable must not pull the camera out to its off-stage pose.
            if (model is CubismModel && !string.IsNullOrEmpty(Drawable))
                rect.Intersect(new RectangleF(0, 0, 1, 1));
            if (rect.Width <= 0 || rect.Height <= 0) return null;
            return new PointF(rect.X + rect.Width * .5f, rect.Y + rect.Height * .5f);
        }
    }

    internal sealed class TouchSwitch
    {
        public TouchSwitch Horizontal { get; set; }
        public string Parameter { get; set; }
        public float Target { get; set; }
        public float Seconds { get; set; }
        public float[] Steps { get; set; }
        public int DragAxis { get; set; }
        public string[] ResetOn { get; set; }
        public bool KeepPosition { get; set; }
        public string[] PreserveOn { get; set; }
    }

    internal sealed class ClickRange
    {
        public string Parameter { get; set; }
        public float Minimum { get; set; }
        public float Maximum { get; set; }
        public string Action { get; set; }
        public string NextIdle { get; set; }
    }

    internal sealed class TimedInteraction
    {
        public bool Automatic { get; set; }
        public string NextIdle { get; set; }
        public ClickRange[] Branches { get; set; }

        internal ClickRange SelectBranch(CubismModel live)
        {
            if (Branches == null || Branches.Length == 0) return null;
            float value;
            if (live == null || !live.TryReadParameter(Branches[0].Parameter, out value)) return null;
            foreach (var branch in Branches)
                if (branch.Minimum <= value && value < branch.Maximum) return branch;
            return null;
        }

        public string Target { get; set; }
        public string HitAction { get; set; }
        public float Threshold { get; set; }
        public string StepLabel { get; set; }
        public string Result { get; set; }
        public string Follow { get; set; }
        // Earliest time to resume this stage after a successful hit, in seconds.
        public Dictionary<string, float> ResumeAfter { get; set; }
    }

    internal sealed class InteractionStates
    {
        internal InteractionBoard Board;
        public Dictionary<string,string[]> ActiveIn { get; set; }
        public Dictionary<string,string[]> CycleAfter { get; set; }
        public string[] VisibleOnly { get; set; }
        public Dictionary<string, string> After { get; set; }
        // idle_focus destinations belong to individual drawables sharing the same "idle" action.
        public Dictionary<string, string> Focus { get; set; }
        public Dictionary<string, TouchSwitch> Switches { get; set; }
        public Dictionary<string, string[]> Alternatives { get; set; }
        public Dictionary<string, string> Actions { get; set; }
        public Dictionary<string, string> Drags { get; set; }
        public Dictionary<string, TimedInteraction> Timed { get; set; }
        public Dictionary<string, string> Hints { get; set; }

        // The CN ship_l2d table defines destination idle clips independently of action numbers.
        public static InteractionStates Read(string file)
        {
            string path = Path.Combine(AppPaths.BaseDir, "data", "interaction-states.json");
            const string suffix = ".model3.json";
            if (!file.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;
            string name = Path.GetFileName(file);
            string key = name.Substring(0, name.Length - suffix.Length).ToLowerInvariant();
            var all = new JavaScriptSerializer().Deserialize<Dictionary<string, InteractionStates>>(File.ReadAllText(path));
            InteractionStates states;
            return all.TryGetValue(key, out states) ? states : null;
        }
    }

    internal sealed class InteractionProfile
    {
        public List<TouchZone> Zones { get; set; }
        public List<string> Removed { get; set; }
        [ScriptIgnore]
        public InteractionStates States { get; private set; }
        public int Version { get; set; }
        public int Delay { get; set; }
        public bool Muted { get; set; }
        public bool AutoPlay { get; set; }
        public bool DisableTouch { get; set; }
        public string AudioFolder { get; set; }

        public static string Find(PreviewModel model, params string[] candidates)
        {
            foreach (string name in candidates)
            {
                var clip = model.Clips.Find(c => string.Equals(c.Label, name, StringComparison.OrdinalIgnoreCase));
                if (clip != null) return clip.Label;
            }
            return "";
        }

        // Cross-trigger actions from the CN ship_l2d table. Albion's TouchDrag16
        // uses a body tap in this preview because its lantern layer is inactive.
        private static Dictionary<string,string[]> Triggers(CubismModel live, string file)
        {
            if (live == null) return null;
            if (live.IsLegacy) return ReadTriggers(file);
            return live.RuleEntry == null ? null : live.RuleEntry.Triggers;
        }

        private static Dictionary<string, string[]> ReadTriggers(string file)
        {
            string path = Path.Combine(AppPaths.BaseDir, "data", "interaction-actions.json");
            if (!File.Exists(path)) return null;
            string name = Path.GetFileName(file);
            const string suffix = ".model3.json";
            if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return null;
            name = name.Substring(0, name.Length - suffix.Length).ToLowerInvariant();
            var data = new JavaScriptSerializer().Deserialize<Dictionary<string, Dictionary<string, string[]>>>(File.ReadAllText(path));
            Dictionary<string, string[]> map;
            return data.TryGetValue(name, out map) ? map : null;
        }

        private static string ClickAction(PreviewModel model, Dictionary<string, string[]> triggers, string id, string fallback)
        {
            string[] choices;
            if (triggers == null || !triggers.TryGetValue(id, out choices)) return fallback;
            string action = Find(model, choices);
            return action.Length > 0 ? action : fallback;
        }

        private static bool IsSpineDrag(string label)
        {
            return Regex.IsMatch(label, @"^(?:touch_drag|drag|tuozhuai)(?:_?(?:ex|head|body|special))?_?[0-9]*$",
                RegexOptions.IgnoreCase);
        }

        public static InteractionProfile Defaults(PreviewModel model, string file)
        {
            var profile = new InteractionProfile { Zones = new List<TouchZone>() };
            var areas = HitDetection.Detect(model, file);
            bool spine = model is SpineModel || model is LayeredPainting;
            var fallback = model.Clips.Where(c => c.Label != model.Clips[0].Label &&
                (!spine || (!IsSpineDrag(c.Label) &&
                    !Regex.IsMatch(c.Label, @"^(?:change_in|change_out|login|ex|normal2?|stand|.*_(?:normal|hx))$", RegexOptions.IgnoreCase) &&
                    !model.SpineEngine.IsKnownIdle(c.Label)))).Select(c => c.Label).ToList();
            string[] keys = { "head", "special", "body" };
            string[] titles = { "摸头", "特殊触摸", "普通触摸" };
            string[] actions = {
                Find(model, "touch_head", "motou", "bq1", "bq", "1"),
                Find(model, "touch_special", "ex1", "touch_2", "bq2", "2"),
                Find(model, "touch_body", "touch", "main_1", "bq3", "3")
            };
            for (int i = 0; i < keys.Length; i++)
            {
                RectangleF rect;
                if (!areas.TryGetValue(keys[i], out rect)) continue;
                string id = "Touch" + char.ToUpperInvariant(keys[i][0]) + keys[i].Substring(1);
                string action = actions[i];
                if (action.Length == 0 && fallback.Count > 0) action = fallback[i % fallback.Count];
                var zone = new TouchZone { Name = titles[i], Drawable = id, Click = action, Drag = "", Cue = "" };
                zone.SetBounds(rect);
                if (keys[i] == "special") profile.Zones.Insert(0, zone);
                else profile.Zones.Add(zone);
            }
            var live = model as CubismModel;
            if (model.SpineEngine != null)
            {
                model.SpineEngine.PopulateZones(profile);
                model.SpineEngine.Attach(profile);
            }
            if (live!=null) file=live.Key+".model3.json";
            if (live != null)
            {
                profile.States = LiveCatalog.Link(live, live.IsLegacy ? InteractionStates.Read(file) : null);
                profile.AddModelAreas(model, Triggers(live, file));
                live.Engine.Attach(profile);
            }
            foreach (var zone in profile.Zones)
            {
                zone.AutoClick=zone.Click;
                zone.AutoDrag=zone.Drag;
            }
            profile.Remember();
            return profile;
        }

        // Re-evaluate automatic choices on every load. Keep edits and deletions local.
        public void ReconcileSpine(InteractionProfile fresh, PreviewModel model)
        {
            foreach (var basis in fresh.Zones)
            {
                var zone = Zones.Find(z => z.Drawable == basis.Drawable);
                if (zone == null)
                {
                    if (basis.Drawable.StartsWith("SpineHit:", StringComparison.Ordinal)) Zones.Add(basis);
                    continue;
                }
                zone.FrameRelative = basis.FrameRelative;
                if (zone.AutoClick != null && zone.Click != zone.AutoClick) zone.ManualClick = true;
                if (!string.IsNullOrEmpty(zone.Drag) && zone.Drag != zone.AutoDrag &&
                    (zone.AutoDrag != null || !IsSpineDrag(zone.Drag))) zone.ManualDrag = true;
                if (!zone.ManualDrag) zone.Drag = zone.AutoDrag = basis.Drag;
                if (!zone.ManualClick) zone.Click = zone.AutoClick = basis.Click;
            }
            model.SpineEngine.Attach(this);
        }

        public void Reconcile(InteractionProfile fresh, CubismModel model)
        {
            States=fresh.States;
            // Old automatic channels may no longer exist after a whole-skin fallback.
            // Keep the editor row, location and manual overrides, but retire stale bindings.
            foreach (var old in Zones)
            {
                if (string.IsNullOrEmpty(old.Drawable) || fresh.Zones.Any(z =>
                    string.Equals(z.Drawable, old.Drawable, StringComparison.OrdinalIgnoreCase))) continue;
                if (!old.ManualClick && old.AutoClick != null && old.Click == old.AutoClick) old.Click = old.AutoClick = "";
                if (!old.ManualDrag && old.AutoDrag != null && old.Drag == old.AutoDrag) old.Drag = old.AutoDrag = "";
            }
            foreach (var basis in fresh.Zones)
            {
                var zone=Zones.FirstOrDefault(z=>string.Equals(z.Drawable,basis.Drawable,StringComparison.OrdinalIgnoreCase));
                if (zone==null)
                {
                    if (Zones.Count<100 && (Removed==null || !Removed.Contains(basis.Drawable, StringComparer.OrdinalIgnoreCase)) &&
                        (basis.IsDrag() || model.Engine.HasZone(basis.Drawable) || basis.Drawable.StartsWith("TouchIdle",StringComparison.OrdinalIgnoreCase)))
                        Zones.Add(basis);
                    continue;
                }
                bool numbered=basis.IsDrag() || basis.Drawable.StartsWith("TouchIdle",StringComparison.OrdinalIgnoreCase);
                string expected=numbered ? DefaultAction(model,basis.Drawable) : basis.Click;
                // In older files the editor did not record the source of an assignment.
                if (zone.AutoClick==null && zone.Click!=expected && zone.Click!=basis.Click)
                    zone.ManualClick=true;
                if (zone.AutoDrag==null && zone.Drag!=basis.Drag && (!basis.IsDrag() || zone.Drag!=expected))
                    zone.ManualDrag=true;
                if (!zone.ManualClick && (zone.AutoClick==null || zone.Click==zone.AutoClick)) zone.Click=basis.Click;
                if (!zone.ManualDrag && (zone.AutoDrag==null || zone.Drag==zone.AutoDrag)) zone.Drag=basis.Drag;
                zone.AutoClick=basis.Click;
                zone.AutoDrag=basis.Drag;
            }
            model.Engine.Attach(this);
        }

        public void MarkRemoved(TouchZone zone)
        {
            if (string.IsNullOrEmpty(zone.Drawable)) return;
            if (Removed==null) Removed=new List<string>();
            if (!Removed.Contains(zone.Drawable, StringComparer.OrdinalIgnoreCase)) Removed.Add(zone.Drawable);
        }

        internal static string DefaultAction(PreviewModel model, string id)
        {
            bool drag = id.StartsWith("TouchDrag", StringComparison.OrdinalIgnoreCase);
            string number = id.Substring("TouchDrag".Length);
            if (!drag && number.Length == 0) return Find(model, "touch_idle");
            string action = drag ? Find(model, "touch_drag" + number, "drag" + number)
                                 : Find(model, "touch_idle" + number, "idle" + number);
            return action;
        }

        private void AddModelAreas(PreviewModel model, Dictionary<string, string[]> triggers)
        {
            int oldVersion = Version;
            Version = States != null && States.Drags != null ? 6 : 5;
            var live = model as CubismModel;
            if (live == null || live.Snapshot.Source == "basic") return;
            foreach (string id in live.DrawableIds)
            {
                if (string.IsNullOrEmpty(id) || Zones.Count >= 100) continue;
                // An explicit deletion must survive later binding migrations.
                if (Removed != null && Removed.Contains(id, StringComparer.OrdinalIgnoreCase)) continue;
                bool drag = id.StartsWith("TouchDrag", StringComparison.OrdinalIgnoreCase);
                bool numbered = drag || id.StartsWith("TouchIdle", StringComparison.OrdinalIgnoreCase);
                if (!numbered && !live.Engine.HasZone(id)) continue;
                if (Zones.Any(z => string.Equals(z.Drawable, id, StringComparison.OrdinalIgnoreCase))) continue;
                RectangleF box;
                bool visible = HitDetection.TryDrawableBounds(model, id, out box);
                string action = numbered ? DefaultAction(model, id) : "";
                var sequence = InteractionSequence.Lookup(live, id);
                // Only newly supported drawables had no possible numbered binding.
                bool newBinding = States != null && States.Drags != null &&
                    States.Drags.ContainsKey(id) && action.Length == 0;
                bool hasSequence = sequence != null;
                newBinding = newBinding || hasSequence;
                if (oldVersion >= 4 && !newBinding) continue;
                // A saved v2 list already contains the initial areas. Keep user deletions.
                if (!newBinding && visible && (oldVersion >= 2 || (oldVersion == 1 && drag))) continue;
                if (!newBinding && oldVersion == 3 && States != null) continue;
                string click = ClickAction(model, triggers, id, action);
                string number = numbered ? id.Substring("TouchDrag".Length) : id;
                var zone = new TouchZone { Name = (drag ? "拖动 " : "互动 ") + number, Drawable = id,
                    Click = click, Drag = "", Cue = "" };
                ApplyBindings(live, zone, action);
                if (hasSequence && !string.IsNullOrEmpty(sequence.Sequence[0])) zone.Click = Find(live, sequence.Sequence[0]);
                int cell = States == null || States.Board == null ? -1 : States.Board.Index(id);
                if (cell >= 0)
                {
                    zone.Name = "落子 " + (cell + 1);
                    zone.Drag = zone.Click = "";
                }
                if (live.Engine.HasZone(id))
                {
                    // Register by the rule table's static capability. A zone that
                    // only becomes available in another idle must still exist, so
                    // Attach()/Refresh() can hide and restore it as scenes change.
                    var capability = live.Engine.GetStaticCapability(zone);
                    if (capability == ZoneCapability.None && !live.RuleEntry.Rules.Any(r => r.Id == id && r.Type == 7)) continue;
                    if (!L2dRuleEngine.CanDrag(capability)) zone.Drag = "";
                    if (!numbered) zone.Name = id;
                }
                else if (zone.Click.Length == 0 && !hasSequence && cell < 0 && string.IsNullOrEmpty(zone.Drag)) continue;
                zone.SetBounds(box);
                Zones.Add(zone);
            }
        }

        private void ApplyBindings(CubismModel live, TouchZone zone, string numbered)
        {
            if (States == null || string.IsNullOrEmpty(zone.Drawable)) return;
            string target;
            TouchSwitch toggle;
            if (States.Actions != null && States.Actions.TryGetValue(zone.Drawable, out target) && Find(live, target).Length > 0)
                zone.Click = target;
            if (States.Switches != null && States.Switches.TryGetValue(zone.Drawable, out toggle) && live.HasParameter(toggle.Parameter))
                zone.Click = toggle.Parameter;
            if (States.Drags != null &&
                States.Drags.TryGetValue(zone.Drawable, out target) &&
                Find(live, target).Length > 0)
                zone.Drag = target;
        }

        public void Upgrade(PreviewModel model, string file)
        {
            var live = model as CubismModel;
            States = live == null ? null : LiveCatalog.Link(live, live.IsLegacy ? InteractionStates.Read(file) : null);
            if (live != null && Version < 6 && States != null && States.Drags != null)
            {
                foreach (var zone in Zones)
                {
                    if (!zone.IsDrag() && (zone.Drawable == null || !zone.Drawable.StartsWith("TouchIdle"))) continue;
                    string numbered = DefaultAction(model, zone.Drawable);
                    if (numbered.Length > 0 && zone.Click == numbered)
                        ApplyBindings(live, zone, numbered);
                }
                if (Version >= 4)
                {
                    AddModelAreas(model, null);
                    return;
                }
            }
            if (Version >= 5) return;
            if (live != null && States != null && States.Focus != null && States.Switches != null)
            {
                foreach (var zone in Zones)
                {
                    TouchSwitch rule;
                    if (string.IsNullOrEmpty(zone.Drawable) || !zone.Drawable.StartsWith("TouchIdle", StringComparison.OrdinalIgnoreCase) ||
                        !States.Switches.TryGetValue(zone.Drawable, out rule) || !live.HasParameter(rule.Parameter)) continue;
                    // Upgrade only the old numbered idle fallback, preserving custom bindings.
                    if (zone.Click == DefaultAction(model, zone.Drawable) && string.IsNullOrEmpty(zone.Drag))
                        zone.Click = rule.Parameter;
                }
            }
            if (Version == 4)
            {
                Version = 5;
                return;
            }
            Zones.RemoveAll(z => z.Drawable == "TouchIdle" && z.Click == "idle" &&
                string.IsNullOrEmpty(z.Drag) && string.IsNullOrEmpty(z.Cue) && Find(model, "touch_idle").Length == 0);
            var triggers = Triggers(live, file);
            if (Version < 2)
            {
                Version = 1;
                foreach (var zone in Zones)
                {
                    if (!zone.IsDrag()) continue;
                    string action = DefaultAction(model, zone.Drawable);
                    if (string.IsNullOrEmpty(zone.Click) && string.IsNullOrEmpty(zone.Cue))
                        zone.Click = ClickAction(model, triggers, zone.Drawable, action);
                }
            }
            AddModelAreas(model, triggers);
        }

        public string FocusIdle(PreviewModel model, TouchZone zone)
        {
            string target;
            if (zone.ManualClick || zone.Click != "idle" || States == null || States.Focus == null ||
                string.IsNullOrEmpty(zone.Drawable) || !States.Focus.TryGetValue(zone.Drawable, out target))
                return null;
            return Find(model, target);
        }

        internal string DirectionalDrag(CubismModel live, TouchZone zone, float dx, float dy)
        {
            if (live == null || zone == null || !zone.IsDrag() || zone.ManualDrag || zone.ManualClick ||
                string.IsNullOrEmpty(zone.AutoDrag) || zone.Drag != zone.AutoDrag || zone.Click != zone.AutoClick ||
                States == null || (States.Switches != null && States.Switches.ContainsKey(zone.Drawable)) ||
                (States.Focus != null && States.Focus.ContainsKey(zone.Drawable))) return null;
            var entry = live.RuleEntry;
            if (entry == null || entry.Rules == null) return null;
            var rule = entry.Rules.FirstOrDefault(r => r != null &&
                string.Equals(r.Id, zone.Drawable, StringComparison.OrdinalIgnoreCase));
            if (rule == null || Math.Abs(rule.Axis) != 1 || string.IsNullOrEmpty(rule.Horizontal) ||
                string.IsNullOrEmpty(rule.Parameter)) return null;
            var actions = (rule.Actions ?? new string[0]).Select(a => Find(live, a))
                .Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (actions.Length < 2 || zone.Drag != actions[0] || zone.Click != actions[0]) return null;
            string horizontal = Find(live, rule.Horizontal), vertical = Find(live, rule.Parameter);
            if (horizontal.Length == 0 || vertical.Length == 0 || horizontal == vertical ||
                !actions.Contains(horizontal, StringComparer.OrdinalIgnoreCase) ||
                !actions.Contains(vertical, StringComparer.OrdinalIgnoreCase)) return null;
            return Math.Abs(dx * live.Size.X) > Math.Abs(dy * live.Size.Y) ? horizontal : vertical;
        }

        internal void BindAvailability()
        {
            foreach (var zone in Zones)
            {
                zone.FollowZone = string.IsNullOrEmpty(zone.Drawable) && !string.IsNullOrEmpty(zone.FollowDrawable)
                    ? Zones.Find(z => z.Drawable == zone.FollowDrawable) : null;
                zone.RequireVisible = States != null && States.VisibleOnly != null &&
                    Array.IndexOf(States.VisibleOnly, zone.Drawable) >= 0;
                zone.ActiveIn = null;
                if (States != null && States.ActiveIn != null && !string.IsNullOrEmpty(zone.Drawable))
                    States.ActiveIn.TryGetValue(zone.Drawable, out zone.ActiveIn);
            }
        }

        public string ConfiguredIdle(CubismModel model, string action)
        {
            string[] options;
            if (States != null && States.CycleAfter != null && States.CycleAfter.TryGetValue(action, out options) &&
                options != null && options.Length > 0)
            {
                // Enter the first available layout from home. A reshuffle advances
                // from the current layout instead of guessing from the action number.
                int start = Array.FindIndex(options, x => string.Equals(x, model.IdleLabel, StringComparison.OrdinalIgnoreCase));
                int previous;
                if (start < 0 && lastDestination.TryGetValue(action, out previous)) start = previous;
                for (int step = 1; step <= options.Length; step++)
                {
                    string available = Find(model, options[(start + step) % options.Length]);
                    if (available.Length > 0)
                    {
                        lastDestination[action] = (start + step) % options.Length;
                        return available;
                    }
                }
            }
            string next;
            if (States != null && States.After != null && States.After.TryGetValue(action, out next))
            {
                string label = Find(model, next);
                if (label.Length > 0) return label;
            }
            return null;
        }

        private readonly Dictionary<string, int> nextChoice = new Dictionary<string, int>();

        private readonly Dictionary<string, int> lastDestination = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        internal void ResetChoices()
        {
            nextChoice.Clear();
            lastDestination.Clear();
        }

        public string ResolveClick(PreviewModel model, TouchZone zone)
        {
            string[] options;
            if (zone.ManualClick || States == null || States.Alternatives == null || string.IsNullOrEmpty(zone.Drawable) ||
                !States.Alternatives.TryGetValue(zone.Drawable, out options) || options.Length == 0 ||
                zone.Click != options[0]) return zone.Click;
            int index;
            nextChoice.TryGetValue(zone.Drawable, out index);
            for (int i = 0; i < options.Length; i++)
            {
                string choice = options[index];
                index = (index + 1) % options.Length;
                if (Find(model, choice).Length == 0) continue;
                nextChoice[zone.Drawable] = index;
                return choice;
            }
            return zone.Click;
        }

        internal TouchSwitch DragSwitch(TouchZone zone, CubismModel live)
        {
            if (zone == null || zone.ManualDrag || live == null || string.IsNullOrEmpty(zone.Drawable)) return null;
            TouchSwitch rule;
            if (States != null && States.Switches != null && States.Switches.TryGetValue(zone.Drawable, out rule) &&
                rule.DragAxis != 0) return rule;
            return SwitchFor(zone, live);
        }

        public TouchSwitch SwitchFor(TouchZone zone, CubismModel live)
        {
            if (zone == null || live == null || string.IsNullOrEmpty(zone.Drawable)) return null;
            if (zone.ManualClick || live.Snapshot.Source == "basic") return null;
            if (States == null) return live.IsLegacy ? live.NamedSwitch(zone) : null;
            TouchSwitch toggle;
            if (States.Switches == null || !States.Switches.TryGetValue(zone.Drawable, out toggle))
                return live.IsLegacy ? live.NamedSwitch(zone) : null;
            if (zone.Click != toggle.Parameter) return null;
            return toggle;
        }

        // The canvas axes have different pixel scales. Compare distances in screen pixels.
        internal struct Candidates
        {
            internal TouchZone ClickZone, DragZone;
        }

        private struct Candidate
        {
            internal TouchZone Zone;
            private int priority, order;
            private double area;

            internal void Consider(TouchZone zone, int rank, double size, int sourceOrder)
            {
                if (Zone != null && (rank < priority || (rank == priority &&
                    (size > area || (size == area && sourceOrder < order))))) return;
                Zone = zone;
                priority = rank;
                area = size;
                order = sourceOrder;
            }
        }

        internal static ZoneCapability Capability(PreviewModel model, TouchZone zone)
        {
            var live = model as CubismModel;
            if (live != null) return live.Engine.GetCapability(zone);
            if (model.SpineEngine != null) return model.SpineEngine.GetCapability(zone);
            bool click = !string.IsNullOrEmpty(zone.Click) || !string.IsNullOrEmpty(zone.Cue);
            if (!string.IsNullOrEmpty(zone.Drag)) return click ? ZoneCapability.ClickAndDrag : ZoneCapability.DragFree;
            return click ? ZoneCapability.Click : ZoneCapability.None;
        }

        internal Candidates HitCandidates(PreviewModel model, PointF point, TouchZone timed)
        {
            var live = model as CubismModel;
            Candidate click = new Candidate(), drag = new Candidate();
            foreach (var zone in Zones)
            {
                double area;
                if (!HitDetection.Contains(model, zone, point, out area)) continue;
                var capability = Capability(model, zone);
                bool custom = string.IsNullOrEmpty(zone.Drawable);
                if (zone == timed || capability == ZoneCapability.Click || capability == ZoneCapability.ClickAndDrag ||
                    capability == ZoneCapability.Hold)
                    click.Consider(zone, zone == timed ? 2 : custom || zone.ManualClick ? 1 : 0, area,
                        live == null ? 0 : live.Engine.SourceOrder(zone, false));
                if (L2dRuleEngine.CanDrag(capability))
                    drag.Consider(zone, custom || zone.ManualDrag ? 1 : 0, area,
                        live == null ? 0 : live.Engine.SourceOrder(zone, true));
            }
            return new Candidates { ClickZone = click.Zone, DragZone = drag.Zone };
        }

        // Each preview is a separate process. Compare its original snapshot
        // with the latest file before replacing that file.
        private string baseline;
        private string savedContent;

        private void AssignIds()
        {
            var used = new HashSet<string>();
            for (int i = 0; i < Zones.Count; i++)
            {
                var z = Zones[i];
                if (string.IsNullOrEmpty(z.ZoneId))
                    z.ZoneId = string.IsNullOrEmpty(z.Drawable) ? "legacy:" + i : "mesh:" + z.Drawable;
                if (!used.Add(z.ZoneId)) throw new InvalidDataException("触点标识重复");
            }
        }

        internal void Remember()
        {
            AssignIds();
            baseline = new JavaScriptSerializer().Serialize(this);
        }

        public static InteractionProfile Load(string file)
        {
            var profile = new JavaScriptSerializer().Deserialize<InteractionProfile>(File.ReadAllText(file));
            if (profile == null || profile.Zones == null || profile.Zones.Count > 100 ||
                profile.Zones.Any(z => z == null || string.IsNullOrEmpty(z.Name) || (!(z.Width > 0 && z.Height > 0) &&
                    !(z.Width == 0 && z.Height == 0 && !string.IsNullOrEmpty(z.Drawable)))))
                throw new InvalidDataException("触摸配置无效");
            profile.Delay = Math.Max(-10000, Math.Min(10000, profile.Delay));
            profile.Remember();
            profile.savedContent = profile.baseline;
            return profile;
        }

        internal sealed class Conflict : IOException
        {
            internal Conflict(string item) : base("其他窗口已修改“" + item + "”，本次修改未写入。") { }
        }

        private static T Merge<T>(T original, T local, T disk, string item, T persisted)
        {
            // The working baseline can include automatic migrations that have
            // not yet been written. Preserve a concurrent edit over a migration.
            if (object.Equals(local, original)) return object.Equals(disk, persisted) ? original : disk;
            if (object.Equals(disk, persisted) || object.Equals(disk, original) || object.Equals(local, disk)) return local;
            throw new Conflict(item);
        }

        private static Tuple<RectangleF, PointF, string, string> Placement(TouchZone zone)
        {
            return Tuple.Create(new RectangleF(zone.X, zone.Y, zone.Width, zone.Height),
                new PointF(zone.OffsetX, zone.OffsetY), zone.Drawable, zone.FollowDrawable);
        }

        private static void MergeZone(TouchZone old, TouchZone edit, TouchZone disk, TouchZone persisted)
        {
            string label = edit.Name;
            // A manual flag and its action form one binding. Merging them
            // independently can attach an automatic action to a manual clear.
            var click = Merge(Tuple.Create(old.Click, old.ManualClick),
                Tuple.Create(edit.Click, edit.ManualClick), Tuple.Create(disk.Click, disk.ManualClick),
                label + "点击动作", Tuple.Create(persisted.Click, persisted.ManualClick));
            disk.Click = click.Item1;
            disk.ManualClick = click.Item2;
            var drag = Merge(Tuple.Create(old.Drag, old.ManualDrag),
                Tuple.Create(edit.Drag, edit.ManualDrag), Tuple.Create(disk.Drag, disk.ManualDrag),
                label + "拖动动作", Tuple.Create(persisted.Drag, persisted.ManualDrag));
            disk.Drag = drag.Item1;
            disk.ManualDrag = drag.Item2;
            disk.Cue = Merge(old.Cue, edit.Cue, disk.Cue, label + "语音", persisted.Cue);
            disk.AutoClick = Merge(old.AutoClick, edit.AutoClick, disk.AutoClick, label, persisted.AutoClick);
            disk.AutoDrag = Merge(old.AutoDrag, edit.AutoDrag, disk.AutoDrag, label, persisted.AutoDrag);
            disk.Name = Merge(old.Name, edit.Name, disk.Name, label, persisted.Name);
            var place = Merge(Placement(old), Placement(edit), Placement(disk), label + "位置", Placement(persisted));
            disk.SetBounds(place.Item1);
            disk.OffsetX = place.Item2.X;
            disk.OffsetY = place.Item2.Y;
            disk.Drawable = place.Item3;
            disk.FollowDrawable = place.Item4;
        }

        private void MergeInto(InteractionProfile disk)
        {
            var json = new JavaScriptSerializer();
            var old = json.Deserialize<InteractionProfile>(baseline);
            var persisted = json.Deserialize<InteractionProfile>(savedContent ?? baseline);
            disk.Delay = Merge(old.Delay, Delay, disk.Delay, "语音延迟", persisted.Delay);
            disk.Muted = Merge(old.Muted, Muted, disk.Muted, "静音", persisted.Muted);
            disk.AutoPlay = Merge(old.AutoPlay, AutoPlay, disk.AutoPlay, "自动播放", persisted.AutoPlay);
            disk.DisableTouch = Merge(old.DisableTouch, DisableTouch, disk.DisableTouch, "互动", persisted.DisableTouch);
            disk.AudioFolder = Merge(old.AudioFolder, AudioFolder, disk.AudioFolder, "语音目录", persisted.AudioFolder);
            disk.Version = Math.Max(Version, disk.Version);
            var before = new HashSet<string>(old.Removed ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var originalRemoved = new HashSet<string>(persisted.Removed ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var after = new HashSet<string>(Removed ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var onDisk = new HashSet<string>(disk.Removed ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in before.Concat(originalRemoved).Concat(after).Concat(onDisk).Distinct(StringComparer.OrdinalIgnoreCase))
                if (Merge(before.Contains(id), after.Contains(id), onDisk.Contains(id), id, originalRemoved.Contains(id)))
                    removed.Add(id);
            disk.Removed = removed.Count == 0 ? null : removed.ToList();

            foreach (var prior in old.Zones)
            {
                var edit = Zones.Find(z => z.ZoneId == prior.ZoneId);
                var current = disk.Zones.Find(z => z.ZoneId == prior.ZoneId);
                var original = persisted.Zones.Find(z => z.ZoneId == prior.ZoneId);
                if (edit != null && current != null)
                {
                    MergeZone(prior, edit, current, original ?? prior);
                }
                else if (edit != null)
                {
                    if (original == null && (disk.Removed == null || string.IsNullOrEmpty(prior.Drawable) ||
                        !disk.Removed.Contains(prior.Drawable, StringComparer.OrdinalIgnoreCase)))
                        disk.Zones.Insert(Math.Min(Zones.IndexOf(edit), disk.Zones.Count), edit);
                    else if (json.Serialize(edit) != json.Serialize(prior)) throw new Conflict(prior.Name);
                }
                else if (current != null)
                {
                    if (json.Serialize(current) != json.Serialize(original ?? prior)) throw new Conflict(prior.Name);
                    disk.Zones.Remove(current);
                }
            }
            // A migration can remove zones before the working baseline is
            // recorded. Retain a concurrent edit to such a zone.
            foreach (var original in persisted.Zones)
            {
                if (old.Zones.Any(z => z.ZoneId == original.ZoneId) ||
                    Zones.Any(z => z.ZoneId == original.ZoneId)) continue;
                var current = disk.Zones.Find(z => z.ZoneId == original.ZoneId);
                if (current != null && json.Serialize(current) == json.Serialize(original))
                    disk.Zones.Remove(current);
            }
            for (int i = 0; i < Zones.Count; i++)
            {
                TouchZone added = Zones[i];
                if (old.Zones.Any(z => z.ZoneId == added.ZoneId)) continue;
                var current = disk.Zones.Find(z => z.ZoneId == added.ZoneId);
                if (current == null) disk.Zones.Insert(Math.Min(i, disk.Zones.Count), added);
                else if (json.Serialize(added) != json.Serialize(current)) throw new Conflict(added.Name);
            }
            if (disk.Zones.Count > 100) throw new Conflict("触点数量已超过 100");
        }

        public bool Save(string file)
        {
            using (var gate = new Mutex(false, @"Local\AzurLaneL2DUnpacker.ProfileSave"))
            {
                try
                {
                    if (!gate.WaitOne(3000)) throw new IOException("配置文件正忙，请重试。");
                }
                catch (AbandonedMutexException) { /* The caller now holds the mutex. */ }
                try { return SaveLocked(file); }
                finally { gate.ReleaseMutex(); }
            }
        }

        private bool SaveLocked(string file)
        {
            AssignIds();
            InteractionProfile result = this;
            if (File.Exists(file))
            {
                var disk = Load(file);
                if (baseline == null) throw new Conflict("交互配置");
                if (disk.savedContent != (savedContent ?? baseline))
                {
                    MergeInto(disk);
                    result = disk;
                }
            }
            else if (savedContent != null) throw new Conflict("配置文件已删除");

            var content = new JavaScriptSerializer().Serialize(result);
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, content);
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            if (result != this)
            {
                Zones = result.Zones;
                Removed = result.Removed;
                Delay = result.Delay;
                Muted = result.Muted;
                AutoPlay = result.AutoPlay;
                DisableTouch = result.DisableTouch;
                AudioFolder = result.AudioFolder;
                Version = result.Version;
                BindAvailability();
            }
            baseline = content;
            savedContent = content;
            return result != this;
        }
    }
}
