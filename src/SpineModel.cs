using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
#if !NO_SPINE
using Spine;
#endif

namespace AzurLaneL2D
{
#if NO_SPINE
    internal static class SpineRuntime
    {
        public static PreviewModel Open(string path)
        {
            throw new InvalidOperationException(@"此版本未编译 Spine 预览。请按 docs\THIRD_PARTY_NOTICES.md 准备 Spine 4.3 的 tools\PreviewRuntime\spine-csharp.dll，再运行 .\build.ps1 -OpenSource 重新编译。");
        }
    }

    // Shared hit-testing and camera code uses these types in 'is' checks.
    // No instance of either model can be created in this build.
    internal abstract class SpineModel : PreviewModel { }
    internal abstract class LayeredPainting : PreviewModel { }
    internal sealed class SpineAnchor
    {
        private readonly RectangleF area;
        internal SpineAnchor(PreviewModel model, RectangleF rect) { area = rect; }
        internal bool Matches(PreviewModel model, RectangleF rect) { return area == rect; }
        internal RectangleF Follow() { return area; }
    }
#else
    internal static class SpineRuntime
    {
        private const string RuntimeName = "spine-csharp";
        private static readonly object Sync = new object();
        private static Assembly loaded;

        static SpineRuntime()
        {
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            return new AssemblyName(args.Name).Name == RuntimeName ? LoadRuntime() : null;
        }

        private static Assembly LoadRuntime()
        {
            lock (Sync)
            {
                if (loaded != null) return loaded;
                string externalPath = Path.Combine(AppPaths.PreviewRuntimeDir, RuntimeName + ".dll");
                byte[] bytes;
                if (File.Exists(externalPath))
                    bytes = File.ReadAllBytes(externalPath);
                else
                {
                    using (var stream = typeof(SpineRuntime).Assembly.GetManifestResourceStream("Preview." + RuntimeName + ".dll"))
                    {
                        if (stream == null) throw Incompatible(new FileNotFoundException(RuntimeName));
                        using (var reader = new BinaryReader(stream))
                            bytes = reader.ReadBytes(checked((int)stream.Length));
                    }
                }
                var assembly = Assembly.Load(bytes);
                if (assembly.GetName().Name != RuntimeName || assembly.GetType("Spine.Color32F") == null)
                    throw Incompatible(new TypeLoadException("Spine.Color32F"));
                return loaded = assembly;
            }
        }

        public static PreviewModel Open(string path)
        {
            try { LoadRuntime(); }
            catch (BadImageFormatException ex) { throw Incompatible(ex); }
            catch (FileLoadException ex) { throw Incompatible(ex); }
            try { return Load(path); }
            catch (TypeLoadException ex) { throw Incompatible(ex); }
            catch (MissingMethodException ex) { throw Incompatible(ex); }
        }

        private static Exception Incompatible(Exception ex)
        {
            return new InvalidOperationException(@"Spine 4.3 组件缺失、损坏或版本不匹配。请按 docs\THIRD_PARTY_NOTICES.md 将兼容的 spine-csharp.dll 放到程序旁的 tools\PreviewRuntime\spine-csharp.dll。", ex);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static PreviewModel Load(string path)
        {
            string[] files = SkinScanner.SpineLayers(Path.GetFullPath(path));
            if (files.Length == 1) return new SpineModel(files[0]);
            return new LayeredPainting(files);
        }
    }

    internal abstract class SpineTouchModel : PreviewModel
    {
        internal override void OverlayExpression(string label)
        {
            foreach (var layer in TouchLayers) layer.SetExpression(label);
        }

        protected void CheckIdleFrame()
        {
            if (Clips.Count == 0) return;
            SelectClip(Clips[0]);
            Apply(0);
            float left = float.PositiveInfinity, bottom = float.PositiveInfinity;
            float right = float.NegativeInfinity, top = float.NegativeInfinity;
            foreach (var mesh in Meshes)
                if (mesh.Alpha > .01f && mesh.Flags == 0 && mesh.Indices != null && mesh.Indices.Length > 0)
                    IncludeMesh(mesh, ref left, ref bottom, ref right, ref top);
            if (!(right > left && top > bottom)) return;
            var frame = new RectangleF(-Origin.X, Origin.Y - Size.Y, Size.X, Size.Y);
            var anim = RectangleF.FromLTRB(left, bottom, right, top);
            var overlap = RectangleF.Intersect(frame, anim);
            RectangleF figure = RectangleF.Empty;
            foreach (var id in new[] { "TouchHead", "TouchBody", "TouchSpecial" })
            {
                var region = Resolve(id);
                if (region.Area > 0) figure = figure.IsEmpty ? region.Box : RectangleF.Union(figure, region.Box);
            }
            if (overlap.Width * overlap.Height >= .35f * anim.Width * anim.Height &&
                (figure.IsEmpty || frame.Contains(figure.Left + figure.Width / 2, figure.Top + figure.Height / 2))) return;
            Size = new PointF(right - left, top - bottom);
            Origin = new PointF(-left, top);
        }

        private static void IncludeMesh(Mesh mesh, ref float left, ref float bottom, ref float right, ref float top)
        {
            for (int i = 0; i < mesh.Points.Length; i += 2)
            {
                left = Math.Min(left, mesh.Points[i]);
                right = Math.Max(right, mesh.Points[i]);
                bottom = Math.Min(bottom, mesh.Points[i + 1]);
                top = Math.Max(top, mesh.Points[i + 1]);
            }
        }

        internal string Key { get; private set; }
        internal SpineRuleEngine Engine { get; private set; }
        internal override SpineRuleEngine SpineEngine { get { return Engine; } }
        protected string activeSkinName = "default";
        internal override string ActiveSkinName { get { return activeSkinName; } }
        private readonly Dictionary<string, SpineHotspotMeta> hotspots =
            new Dictionary<string, SpineHotspotMeta>(StringComparer.OrdinalIgnoreCase);

        protected static string ModelKey(string path, bool layered)
        {
            string stem = SkinScanner.SpineName(path);
            if (layered) stem = Regex.Replace(stem, @"(?:B2|B|M|T)$", "", RegexOptions.IgnoreCase);
            return Regex.Replace(stem.ToLowerInvariant(), "_hx$", "");
        }

        protected void InitializeRules(string path, bool layered)
        {
            Key = ModelKey(path, layered);
            Engine = new SpineRuleEngine(this, Key);
            string folder = Path.GetDirectoryName(path);
            bool nested = layered && string.Equals(Path.GetFileName(folder), SkinScanner.SpineName(path), StringComparison.OrdinalIgnoreCase);
            if (nested) folder = Path.GetDirectoryName(folder);
            try
            {
                string file = Path.Combine(folder, (nested ? Path.GetFileName(folder) : SkinScanner.SpineName(path)) + ".spine-meta.json");
                if (!File.Exists(file)) file = Path.Combine(folder, Key + ".spine-meta.json");
                if (!File.Exists(file)) return;
                var meta = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<SpineMeta>(File.ReadAllText(file));
                if (meta != null && meta.SchemaVersion >= 2 && meta.Hotspots != null)
                    foreach (var item in meta.Hotspots)
                        if (item != null && !string.IsNullOrEmpty(item.Name) && item.Width > 1 && item.Height > 1)
                            hotspots[item.Name] = item;
            }
            catch (Exception) { hotspots.Clear(); }
        }

        internal override bool TryMetaHotspotBounds(string hit, out RectangleF bounds)
        {
            bounds = RectangleF.Empty;
            SpineHotspotMeta item;
            if (string.IsNullOrEmpty(hit)) return false;
            if (!hotspots.TryGetValue(hit, out item))
            {
                string[] aliases = hit == "touch_special" ? new[] { "1", "11" } :
                    hit == "touch_head" ? new[] { "3", "33" } : hit == "touch_body" ? new[] { "2" } : null;
                if (aliases == null || !aliases.Any(k => hotspots.TryGetValue(k, out item))) return false;
            }
            bounds = new RectangleF((Origin.X + item.X) / Size.X, (Origin.Y - item.Y - item.Height) / Size.Y,
                item.Width / Size.X, item.Height / Size.Y);
            return bounds.IntersectsWith(new RectangleF(0, 0, 1, 1));
        }

        internal enum TouchPart { None, Head, Torso, Chest, Arm, FacialDetail, Neck }
        internal abstract SpineModel[] TouchLayers { get; }
        internal sealed class Region
        {
            internal int Group = -1;
            internal readonly List<Mesh> Pieces = new List<Mesh>();
            internal double Maximum, MaxBoxArea, Area, Dx, Dy, Limit;
            internal RectangleF Box;
        }

        private readonly Dictionary<string, Region> regions = new Dictionary<string, Region>();
        protected void ResetRegions() { regions.Clear(); }

        private Region Gather(TouchPart part)
        {
            var region = new Region();
            var layers = TouchLayers;
            // An inset or reflection can repeat the same part on a background
            // layer. Never average its position with the foreground actor.
            for (int i = layers.Length - 1; i >= 0 && region.Pieces.Count == 0; --i)
                layers[i].Collect(part, region);
            // A thin clipping remnant may have many overlapping triangles.
            region.Pieces.RemoveAll(m => m.HitArea < region.Maximum * .02 ||
                m.HitBounds.Width*m.HitBounds.Height < region.MaxBoxArea * .02);
            foreach (var mesh in region.Pieces)
            {
                var raw = mesh.HitBounds;
                region.Box = region.Box.IsEmpty ? raw : RectangleF.Union(region.Box, raw);
                region.Area += mesh.HitArea;
            }
            return region;
        }

        private readonly Dictionary<string, BoneTouchAnchor> anchors = new Dictionary<string, BoneTouchAnchor>();

        protected void BindPose(float duration)
        {
            PoseRevision++;
            anchors.Clear();
            foreach (var layer in TouchLayers) layer.BeginSamples();
            string[] ids = { "TouchHead", "TouchSpecial", "TouchBody" };
            for (int i = 0; i < 10; i++)
            {
                Apply(duration * i / 10f);
                foreach (var existing in anchors.Values) existing.Validate(Size);
                if (i % 2 == 0)
                    foreach (var layer in TouchLayers) layer.SampleSlots(i / 2);
                foreach (string id in ids)
                {
                    if (anchors.ContainsKey(id)) continue;
                    var r = Resolve(id);
                    if (r.Area <= 0) continue;
                    RectangleF box;
                    PointF center;
                    if (HitDetection.Measure(r, r.Box, out box, out center) <= 0) continue;
                    foreach (var layer in TouchLayers)
                    {
                        var anchor = layer.BindBone(r, center);
                        if (anchor == null) continue;
                        anchors[id] = anchor;
                        break;
                    }
                }
            }
            foreach (var existing in anchors.Values) existing.Validate(Size);
            foreach (var layer in TouchLayers) layer.RestartSampling();
            Apply(0);
        }

        private Region Resolve(string id)
        {
            Region r;
            if (string.IsNullOrEmpty(id)) return null;
            if (regions.TryGetValue(id, out r)) return r;
            switch (id)
            {
                case "TouchHead":
                    r = Gather(TouchPart.Head);
                    if (r.Area == 0) r = Gather(TouchPart.FacialDetail);
                    break;
                case "TouchBody": r = Gather(TouchPart.Torso); break;
                case "TouchSpecial":
                    r = Gather(TouchPart.Chest);
                    if (r.Area > 0) break;
                    r = Gather(TouchPart.Torso);
                    bool arm = r.Area == 0;
                    if (arm) r = Gather(TouchPart.Arm);
                    if (r.Area == 0) break;
                    var head = Resolve("TouchHead");
                    var b = r.Box;
                    // A seated pose can expose only the lower torso below a prop.
                    // Prefer the visible neckline over slicing through the prop.
                    if (!arm && head.Area > 0 && head.Box.Top - b.Bottom > head.Box.Height)
                    {
                        var neck = Gather(TouchPart.Neck);
                        if (neck.Area > 0 && neck.Box.Top > b.Bottom && neck.Box.Bottom < head.Box.Bottom)
                        {
                            r = neck;
                            break;
                        }
                    }
                    double dx = (head.Box.Left + head.Box.Right - b.Left - b.Right) / 2;
                    double dy = (head.Box.Top + head.Box.Bottom - b.Top - b.Bottom) / 2;
                    double length = Math.Sqrt(dx*dx + dy*dy);
                    if (arm || head.Area == 0 || length < .001 * Math.Max(b.Width,b.Height))
                    {
                        dx = 0; dy = 1; length = 1;
                    }
                    r.Dx = dx / length;
                    r.Dy = dy / length;
                    HitDetection.Slice(r, arm ? .48 : .44);
                    break;
                default: return null;
            }
            regions[id] = r;
            return r;
        }

        internal override bool TryTouchBounds(string drawable, out RectangleF bounds)
        {
            BoneTouchAnchor fixedPart;
            RectangleF b;
            if (drawable != null && anchors.TryGetValue(drawable, out fixedPart)) b = fixedPart.Bounds;
            else
            {
                var r = Resolve(drawable);
                bounds = RectangleF.Empty;
                if (r == null || r.Area <= 0 || PoseRevision > 0) return false;
                b = r.Box;
            }
            bounds = RectangleF.FromLTRB((Origin.X+b.Left)/Size.X, (Origin.Y-b.Bottom)/Size.Y,
                (Origin.X+b.Right)/Size.X, (Origin.Y-b.Top)/Size.Y);
            return true;
        }

        internal override bool TryTouchContains(string drawable, PointF canvasPoint, out double area)
        {
            var r = Resolve(drawable);
            area = r == null ? 0 : r.Area / (Size.X * Size.Y);
            if (area <= 0) return false;
            double x = canvasPoint.X * Size.X - Origin.X, y = Origin.Y - canvasPoint.Y * Size.Y;
            if (x*r.Dx + y*r.Dy < r.Limit) return false;
            foreach (var mesh in r.Pieces)
                if (HitDetection.ContainsModelPoint(mesh, x, y)) return true;
            return false;
        }

        internal override bool TryTouchAnchor(string drawable, RectangleF viewRect, out PointF anchor)
        {
            BoneTouchAnchor fixedPart;
            if (drawable != null && anchors.TryGetValue(drawable, out fixedPart))
            {
                var center = fixedPart.Center;
                anchor = new PointF((Origin.X + center.X) / Size.X, (Origin.Y - center.Y) / Size.Y);
                if (viewRect.Contains(anchor)) return true;
                RectangleF visible;
                TryTouchBounds(drawable, out visible);
                visible.Intersect(viewRect);
                anchor = new PointF(visible.X + visible.Width / 2, visible.Y + visible.Height / 2);
                return !visible.IsEmpty;
            }
            var r = Resolve(drawable);
            anchor = PointF.Empty;
            if (PoseRevision > 0) return false;
            if (r == null || r.Area <= 0) return false;
            var view = RectangleF.FromLTRB(viewRect.Left*Size.X-Origin.X, Origin.Y-viewRect.Bottom*Size.Y,
                viewRect.Right*Size.X-Origin.X, Origin.Y-viewRect.Top*Size.Y);
            RectangleF box;
            PointF p;
            if (HitDetection.Measure(r, view, out box, out p) <= 0) return false;
            anchor = new PointF((Origin.X+p.X)/Size.X, (Origin.Y-p.Y)/Size.Y);
            return true;
        }
    }

    internal sealed class LayeredPainting : SpineTouchModel
    {
        private readonly List<SpineModel> layers = new List<SpineModel>();

        internal void FindAnchors(SpineAnchor anchor)
        {
            foreach (var layer in layers) anchor.Consider(layer);
        }

        public LayeredPainting(string[] files)
        {
            var textures = new List<Texture>();
            var meshes = new List<Mesh>();
            var bounds = RectangleF.Empty;
            var labels = new HashSet<string>();
            foreach (string file in files)
            {
                var layer = new SpineModel(file, textures.Count, true);
                layers.Add(layer);
                textures.AddRange(layer.Textures);
                meshes.AddRange(layer.Meshes);
                foreach (var clip in layer.Clips)
                    if (labels.Add(clip.Label)) Clips.Add(clip);
                // An effect layer can be empty until an animation attaches it.
                // Keep its tracks and meshes, but leave it out of the initial frame.
                if (layer.Size.IsEmpty) continue;
                var rect = new RectangleF(-layer.Origin.X, layer.Origin.Y - layer.Size.Y, layer.Size.X, layer.Size.Y);
                bounds = bounds.IsEmpty ? rect : RectangleF.Union(bounds, rect);
            }
            touchLayers = layers.ToArray();
            if (bounds.IsEmpty) throw new InvalidDataException("所有 Spine 图层均无可显示范围，请检查资源是否完整。");
            Size = new PointF(bounds.Width, bounds.Height);
            Origin = new PointF(-bounds.Left, bounds.Bottom);
            Scale = 1;
            Textures = textures.ToArray();
            Meshes = meshes.ToArray();
            Order = new int[Meshes.Length];
            for (int i = 0; i < Order.Length; i++) Order[i] = i;
            foreach (var layer in layers)
                if (layer.ActiveSkinName != "default") activeSkinName = layer.ActiveSkinName;
            CheckIdleFrame();
            InitializeRules(SkinScanner.SpinePrimary(files), true);
        }

        internal override bool HasSkin(string name)
        {
            return layers.Exists(layer => layer.HasSkin(name));
        }

        internal override bool SetSkin(string name)
        {
            bool changed = false;
            foreach (var layer in layers) changed |= layer.SetSkin(name);
            if (changed) { activeSkinName = name; ResetRegions(); }
            return changed;
        }

        internal override SpineModel[] TouchLayers { get { return touchLayers; } }
        private readonly SpineModel[] touchLayers;

        public override float SelectClip(Clip clip)
        {
            float duration = 0;
            foreach (var layer in layers) duration = Math.Max(duration, layer.SelectClip(clip));
            if (Engine != null) BindPose(duration);
            return duration;
        }

        public override void Apply(float time)
        {
            ResetRegions();
            foreach (var layer in layers) layer.Apply(time);
        }

        public override void Dispose()
        {
            foreach (var layer in layers) layer.Dispose();
        }
    }

    internal sealed class BoneTouchAnchor
    {
        private readonly Bone bone;
        private readonly PointF start, local;
        private readonly RectangleF reference;

        internal BoneTouchAnchor(Bone bone, PointF center, RectangleF box)
        {
            this.bone = bone;
            start = center;
            reference = box;
            var p = bone.AppliedPose;
            float det = p.A * p.D - p.B * p.C;
            float x = center.X - p.WorldX, y = center.Y - p.WorldY;
            local = new PointF((p.D*x - p.B*y)/det, (p.A*y - p.C*x)/det);
        }

        private bool unstable;
        private PointF canvasSize, last;
        private bool ready;
        internal void Validate(PointF canvas)
        {
            canvasSize = canvas;
            var p = Project();
            if (Math.Abs(p.X - start.X) > canvas.X * .04f ||
                Math.Abs(p.Y - start.Y) > canvas.Y * .04f) unstable = true;
        }

        internal PointF Center
        {
            get
            {
                if (unstable) return start;
                var position = Project();
                if (!canvasSize.IsEmpty && ready)
                {
                    float x = (position.X - last.X) / canvasSize.X, y = (position.Y - last.Y) / canvasSize.Y;
                    if (x*x + y*y > .02f*.02f) return last;
                }
                ready = true;
                return last = position;
            }
        }

        private PointF Project()
        {
            var p = bone.AppliedPose;
            return new PointF(p.WorldX + p.A*local.X + p.B*local.Y,
                p.WorldY + p.C*local.X + p.D*local.Y);
        }

        internal RectangleF Bounds
        {
            get
            {
                var p = Center;
                var box = reference;
                box.Offset(p.X - start.X, p.Y - start.Y);
                return box;
            }
        }
    }

    // Some skeletons label every slot with a serial number. Keep the configured
    // centre and follow local motion using nearby, persistent slot identities.
    internal sealed class SpineAnchor
    {
        private struct Sample
        {
            public SpineModel Layer;
            public BoneTouchAnchor Bone;
            public PointF Start;
            public float Distance;
        }

        private readonly int revision;
        private readonly Sample[] nearest = new Sample[3];
        private readonly PreviewModel frame;
        private readonly RectangleF area;
        private readonly PointF origin;
        private readonly float reach;
        private PointF lastDelta;

        internal SpineAnchor(PreviewModel frame, RectangleF area)
        {
            this.frame = frame;
            revision = frame.PoseRevision;
            this.area = area;
            origin = new PointF((area.X + area.Width / 2) * frame.Size.X - frame.Origin.X,
                frame.Origin.Y - (area.Y + area.Height / 2) * frame.Size.Y);
            reach = Math.Min(frame.TouchFrame.Width * frame.Size.X, frame.TouchFrame.Height * frame.Size.Y) * .32f;
            var layered = frame as LayeredPainting;
            if (layered != null) layered.FindAnchors(this);
            else Consider((SpineModel)frame);
        }

        internal bool Matches(PreviewModel model, RectangleF rect)
        {
            return frame == model && area == rect && revision == model.PoseRevision;
        }

        internal void Consider(SpineModel layer)
        {
            for (int i = 0; i < layer.Meshes.Length; i++)
            {
                RectangleF box;
                if (!layer.StableSlot(i, reach, frame.Size, out box)) continue;
                float size = Math.Max(box.Width, box.Height);
                if (size < reach * .12f || size > reach * 2) continue;
                var center = new PointF(box.X + box.Width / 2, box.Y + box.Height / 2);
                float dx = center.X - origin.X, dy = center.Y - origin.Y;
                float distance = dx * dx + dy * dy;
                if (distance > reach * reach) continue;
                for (int j = 0; j < nearest.Length; j++)
                {
                    if (nearest[j].Layer != null && nearest[j].Distance <= distance) continue;
                    for (int k = nearest.Length - 1; k > j; k--) nearest[k] = nearest[k - 1];
                    nearest[j] = new Sample { Layer = layer, Bone = layer.BoneAt(i, center, box), Start = center, Distance = distance };
                    break;
                }
            }
        }

        internal RectangleF Follow()
        {
            float dx = 0, dy = 0;
            int count = 0;
            foreach (var sample in nearest)
            {
                if (sample.Bone == null) continue;
                var point = sample.Bone.Center;
                float x = point.X - sample.Start.X;
                float y = point.Y - sample.Start.Y;
                if (x * x + y * y > reach * reach) continue;
                dx += x;
                dy += y;
                count++;
            }
            var result = area;
            if (count > 0)
            {
                var delta = new PointF(dx / count / frame.Size.X, -dy / count / frame.Size.Y);
                // A hidden layer may briefly park its entire rig off screen.
                float x = delta.X - lastDelta.X, y = delta.Y - lastDelta.Y;
                if (x*x + y*y < .02f*.02f) lastDelta = delta;
            }
            result.Offset(lastDelta);
            result.Intersect(new RectangleF(0, 0, 1, 1));
            return result;
        }
    }

    internal sealed class SpineModel : SpineTouchModel
    {
        private sealed class Pages : TextureLoader
        {
            private readonly string folder;
            public readonly List<Texture> Images = new List<Texture>();

            public Pages(string folder) { this.folder = folder; }

            public void Load(AtlasPage page, string file)
            {
                file = Path.GetFullPath(file);
                if (!AppUtil.IsSameOrInside(file, folder)) throw new InvalidDataException("图集贴图超出模型目录。");
                if (!File.Exists(file))
                    throw new FileNotFoundException("找不到贴图 " + page.name + "。请连同 _res 包一起重新解包。");
                var image = new Texture(file, page.pma);
                page.rendererObject = Images.Count;
                Images.Add(image);
                if (page.width <= 0) page.width = image.Width;
                if (page.height <= 0) page.height = image.Height;
            }

            public void Unload(object texture) { }
        }

        private readonly Skeleton skeleton;
        private readonly SkeletonClipping clipping = new SkeletonClipping();
        private static readonly int[] Quad = { 0, 1, 2, 2, 3, 0 };
        private readonly Animation idle;
        private Animation animation, pose, expression;

        internal void SetExpression(string label)
        {
            var face = string.IsNullOrEmpty(label) ? null : skeleton.Data.FindAnimation(label);
            expression = face != null && face.Duration == 0 ? face : null;
        }
        private float previousTime = -1;
        private float[] vertices = new float[8];

        private static string AtlasPath(string file)
        {
            string stem = Path.ChangeExtension(file, null);
            if (stem.EndsWith(".skel", StringComparison.OrdinalIgnoreCase)) stem = Path.ChangeExtension(stem, null);
            foreach (string suffix in new[] { ".atlas", ".atlas.txt", ".atlas.dat" })
                if (File.Exists(stem + suffix)) return stem + suffix;
            var atlases = Directory.GetFiles(Path.GetDirectoryName(file), "*.atlas");
            if (atlases.Length == 1) return atlases[0];
            throw new FileNotFoundException("缺少 " + Path.GetFileName(stem) + ".atlas。请在自动查找中选中动态立绘，连同 _res 包重新解包。");
        }

        private static SkeletonData ReadData(string file, Atlas atlas)
        {
            bool json = file.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            string version;
            if (json)
            {
                var metadata = (Dictionary<string, object>)CubismModel.Json(file)["skeleton"];
                version = Convert.ToString(metadata["spine"]);
            }
            else
            {
                using (var stream = File.OpenRead(file))
                {
                    if (stream.Length < 12) throw new InvalidDataException("骨架文件不完整，请重新解包。");
                    version = SkeletonBinary.GetVersionString(stream);
                }
            }
            if (string.IsNullOrEmpty(version) || !version.StartsWith("4.3.", StringComparison.Ordinal))
                throw new InvalidDataException("此骨架的版本为 " + (version ?? "未知") + "。当前窗口支持 Spine 4.3。");
            if (json) return new SkeletonJson(atlas).ReadSkeletonData(file);
            return new SkeletonBinary(atlas).ReadSkeletonData(file);
        }

        private readonly int textureOffset;
        
        private readonly TouchPart[] touchParts;
        private readonly Mesh[] meshesBySlot;

        private RectangleF[,] samples;
        internal void BeginSamples() { samples = new RectangleF[5, Meshes.Length]; }
        internal void RestartSampling() { previousTime = -1; }

        internal void SampleSlots(int step)
        {
            for (int i = 0; i < Meshes.Length; i++)
                if (meshesBySlot[i].Alpha > .05f) SlotBounds(i, out samples[step, i]);
        }

        internal bool StableSlot(int index, float reach, PointF canvas, out RectangleF box)
        {
            box = RectangleF.Empty;
            if (samples == null || !SlotBounds(index, out box)) return false;
            float min = float.MaxValue, max = 0;
            for (int i = 0; i < 5; i++)
            {
                var b = samples[i, index];
                float area = b.Width * b.Height;
                if (area <= 0 || b.Width > canvas.X*.7f || b.Height > canvas.Y*.7f) return false;
                max = Math.Max(max, area);
                min = Math.Min(min, area);
                if (max > min*2) return false;
                for (int j = 0; j < i; j++)
                {
                    var a = samples[j, index];
                    float dx = b.X - a.X + (b.Width - a.Width)/2;
                    float dy = b.Y - a.Y + (b.Height - a.Height)/2;
                    float limit = Math.Min(reach * (i-j == 1 || i-j == 4 ? .45f : .85f), Math.Min(canvas.X, canvas.Y)*.065f);
                    if (dx*dx + dy*dy > limit*limit) return false;
                }
            }
            return true;
        }

        internal BoneTouchAnchor BoneAt(int slot, PointF center, RectangleF box)
        {
            var bone = skeleton.Slots.Items[slot].Bone;
            var p = bone.AppliedPose;
            if (Math.Abs(p.A*p.D - p.B*p.C) < .000001f) return null;
            return new BoneTouchAnchor(bone, center, box);
        }

        internal BoneTouchAnchor BindBone(Region region, PointF center)
        {
            int best = -1;
            double largest = 0;
            for (int i = 0; i < meshesBySlot.Length; i++)
            {
                var mesh = meshesBySlot[i];
                if (mesh.HitArea <= largest || !region.Pieces.Contains(mesh)) continue;
                largest = mesh.HitArea;
                best = i;
            }
            return best < 0 ? null : BoneAt(best, center, region.Box);
        }

        internal bool SlotBounds(int index, out RectangleF box)
        {
            box = RectangleF.Empty;
            var mesh = meshesBySlot[index];
            return mesh != null && mesh.Alpha > .01f && mesh.Flags == 0 && mesh.Indices != null &&
                mesh.Indices.Length > 0 && HitDetection.TryRawDrawableBounds(mesh, out box);
        }

        private readonly int[] groups;
        private readonly SpineModel[] touchLayers;
        internal override SpineModel[] TouchLayers { get { return touchLayers; } }

        internal void Collect(TouchPart target, Region region)
        {
            var slots = skeleton.DrawOrder.AppliedPose;
            for (int i = slots.Count - 1; i >= 0; --i)
            {
                int slot = slots.Items[i].Data.Index;
                if (touchParts[slot] != target || region.Group >= 0 && groups[slot] != region.Group) continue;
                var mesh = Meshes[i];
                RectangleF raw;
                if (!SlotBounds(slot, out raw)) continue;
                region.Group = groups[slot];
                region.Pieces.Add(mesh);
                region.Maximum = Math.Max(region.Maximum, mesh.HitArea);
                region.MaxBoxArea = Math.Max(region.MaxBoxArea, raw.Width*raw.Height);
            }
        }

        private static TouchPart ClassifySlot(string name)
        {
            // Parse once per slot. Keep descriptive suffixes such as shadows and
            // accessories distinct from numbered copies of the body mesh.
            name = Regex.Replace(name.Trim(), @"^\[[^\]]+\]\s*", "").ToLowerInvariant().Replace('-', '_');
            name = Regex.Replace(name, @"^(?:(?:[0-9]+|zb|yb|left|right|l|r|a|b|pose[0-9]*|yc[0-9]*)_)+", "");
            name = Regex.Replace(name, @"_chunse$", "");
            name = Regex.Replace(name, @"(?:_[0-9]+)+$", "");
            name = Regex.Replace(name, @"^(head|face|body|chest|breast|xiong|shenti|qugan|zui|mm|meimao|yanbai|yanzhu)(?:_?[ablr]+)?[0-9]+$", "$1");
            name = Regex.Replace(name, @"^(breast|chest|shenti|xiong|qugan|body|head|face|lian)_?[ablr]$", "$1");
            switch (name)
            {
                case "face": case "head": case "lian": case "tou": case "脸": case "头":
                    return TouchPart.Head;
                case "body": case "torso": case "down_body": case "lower_body": case "body_x":
                case "shenti": case "qugan": case "身体": case "躯干":
                    return TouchPart.Torso;
                case "body_s": case "upper_body": case "chest": case "breast": case "xiong": case "胸":
                    return TouchPart.Chest;
                case "bozi": return TouchPart.Neck;
                case "zui": case "mm": case "meimao": case "yanbai": case "yanzhu":
                    return TouchPart.FacialDetail;
                case "gebo2": case "upperarm": case "upper_arm": case "dabi":
                    return TouchPart.Arm;
                default: return TouchPart.None;
            }
        }

        // The bundled runtime ignores the atlas page's export scale. Convert
        // independently downscaled layers back to the same scene coordinates.
        private static float LayerScale(string atlasPath)
        {
            bool page = false;
            foreach (string line in File.ReadLines(atlasPath))
            {
                string header = line.Trim();
                if (header.Length == 0) continue;
                if (!page) { page = true; continue; }
                int colon = header.IndexOf(':');
                if (colon < 0) break;
                if (!string.Equals(header.Substring(0, colon).Trim(), "scale", StringComparison.OrdinalIgnoreCase)) continue;
                float scale;
                if (float.TryParse(header.Substring(colon + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out scale)
                    && scale > 0 && !float.IsInfinity(scale) && !float.IsInfinity(1f / scale)) return 1f / scale;
                break;
            }
            return 1;
        }

        // Some exports use the default skin only for shared pieces. Select one
        // compatible variant that fills the most unresolved setup attachments.
        private static Skin SelectSkin(SkeletonData data, string explicitDefault)
        {
            if (!string.IsNullOrEmpty(explicitDefault))
            {
                var preferred = data.FindSkin(explicitDefault);
                if (preferred != null) return preferred;
            }
            Skin best = null;
            int bestCount = 0;
            foreach (var skin in data.Skins)
            {
                if (skin == data.DefaultSkin) continue;
                int count = 0;
                foreach (var entry in skin.Attachments)
                {
                    var slot = data.Slots.Items[entry.SlotIndex];
                    if (slot.AttachmentName != entry.Placeholder || !(entry.Attachment is IHasSequence)) continue;
                    if (data.DefaultSkin == null || data.DefaultSkin.GetAttachment(slot.Index, slot.AttachmentName) == null)
                        count++;
                }
                if (count > bestCount || (best == null && data.DefaultSkin == null))
                {
                    best = skin;
                    bestCount = count;
                }
            }
            return best;
        }

        public SpineModel(string path, int textureOffset = 0, bool layered = false)
        {
            this.textureOffset = textureOffset;
            string folder = Path.GetDirectoryName(path);
            var pages = new Pages(folder);
            SkeletonData data;
            string atlasPath = AtlasPath(path);
            float layerScale = layered ? LayerScale(atlasPath) : 1;
            using (var reader = File.OpenText(atlasPath))
            {
                var atlas = new Atlas(reader, folder, pages);
                if (pages.Images.Count == 0) throw new InvalidDataException("Spine 图集没有可用的贴图。");
                data = ReadData(path, atlas);
            }
            Textures = pages.Images.ToArray();
            skeleton = new Skeleton(data);
            if (layerScale != 1) skeleton.SetScale(layerScale, layerScale);
            var entry = SpineCatalog.Get(ModelKey(path, layered));
            var skin = SelectSkin(data, entry == null ? null : entry.DefaultSkin);
            if (skin != null)
            {
                activeSkinName = skin.Name;
                skeleton.SetSkin(skin);
                skeleton.SetupPose();
            }
            Meshes = new Mesh[data.Slots.Count];
            meshesBySlot = new Mesh[Meshes.Length];
            touchLayers = new[] { this };
            groups = new int[data.Slots.Count];
            touchParts = new TouchPart[data.Slots.Count];
            Order = new int[Meshes.Length];
            for (int i = 0; i < Meshes.Length; i++)
            {
                string label = Regex.Replace(data.Slots.Items[i].Name.Trim(), @"^\[[^\]]+\]\s*", "");
                int.TryParse(Regex.Match(label, @"^[0-9]+(?=[_-])").Value, out groups[i]);
                touchParts[i] = ClassifySlot(label);
                Meshes[i] = new Mesh();
                Order[i] = i;
            }
            idle = data.FindAnimation("normal") ?? data.FindAnimation("idle") ?? data.FindAnimation("stand");
            if (idle == null || idle.Duration <= 0)
            {
                foreach (var item in data.Animations)
                    if (item.Duration > 0 && !AppUtil.IsAsmr(item.Name)) { idle = item; break; }
            }
            foreach (var item in data.Animations)
            {
                if (AppUtil.IsAsmr(item.Name)) continue;
                var clip = new Clip { Label = item.Name, Path = item.Name };
                if (item == idle) Clips.Insert(0, clip);
                else Clips.Add(clip);
            }
            float x = data.X * layerScale, y = data.Y * layerScale;
            float width = data.Width * layerScale, height = data.Height * layerScale;
            if (!(width > 0 && height > 0))
            {
                skeleton.UpdateWorldTransform(Physics.Reset);
                skeleton.GetBounds(out x, out y, out width, out height, ref vertices, clipping);
            }
            if (!(width > 0 && height > 0) || float.IsInfinity(width) || float.IsInfinity(height))
            {
                if (layered)
                {
                    Size = Origin = PointF.Empty;
                    Scale = 1;
                    return;
                }
                throw new InvalidDataException(Path.GetFileName(path) +
                    " 单独加载时没有可显示的图层。请在自动查找中选中对应的动态立绘，连同配套资源重新解包。");
            }
            Size = new PointF(width, height);
            Origin = new PointF(-x, y + height);
            Scale = 1;
            // A setup pose can live entirely outside the animated scene. Use
            // the resting pose once, keeping a fixed frame during camera moves.
            // Composite layers need their shared coordinate system.
            if (!layered)
            {
                CheckIdleFrame();
                InitializeRules(path, false);
            }
        }

        internal override bool HasSkin(string name)
        {
            return name == "default" ? skeleton.Data.DefaultSkin != null : skeleton.Data.FindSkin(name) != null;
        }

        internal override bool SetSkin(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            var skin = name == "default" ? skeleton.Data.DefaultSkin : skeleton.Data.FindSkin(name);
            if (skin == null) return false;
            skeleton.SetSkin(skin);
            skeleton.SetupPose();
            previousTime = -1;
            activeSkinName = skin.Name;
            ResetRegions();
            return true;
        }

        public override float SelectClip(Clip clip)
        {
            var selected = clip == null ? null : skeleton.Data.FindAnimation(clip.Path) ?? idle;
            // A zero-length animation switches an expression over the idle loop.
            pose = selected != null && selected.Duration == 0 ? selected : null;
            var resting = Engine == null ? idle : skeleton.Data.FindAnimation(Engine.CurrentIdle) ?? idle;
            animation = pose == null ? selected : resting;
            previousTime = -1;
            float duration = animation == null ? 0 : animation.Duration;
            if (Engine != null) BindPose(duration);
            return duration;
        }

        public override void Apply(float time)
        {
            ResetRegions();
            skeleton.SetupPose();
            float delta = time - previousTime;
            bool reset = previousTime < 0 || delta < 0 || delta > 0.25f;
            if (!reset) skeleton.Update(delta);
            if (animation != null) animation.Apply(skeleton, -1, time, false, null, 1, MixFrom.Setup, false, false, false);
            if (expression != null) expression.Apply(skeleton, -1, 0, false, null, 1, MixFrom.Setup, false, false, false);
            if (pose != null) pose.Apply(skeleton, -1, 0, false, null, 1, MixFrom.Setup, false, false, false);
            skeleton.UpdateWorldTransform(reset ? Physics.Reset : Physics.Update);
            previousTime = time;
            var order = skeleton.DrawOrder.AppliedPose;
            for (int i = 0; i < order.Count; i++)
            {
                var slot = order.Items[i];
                Mesh mesh = Meshes[i];
                mesh.HitMeasured = false;
                meshesBySlot[slot.Data.Index] = mesh;
                mesh.Alpha = 0;
                if (slot.Bone.Active) UpdateMesh(slot, mesh);
                clipping.ClipEnd(slot);
            }
            clipping.ClipEnd();
        }

        private void UpdateMesh(Slot slot, Mesh mesh)
        {
            var state = slot.AppliedPose;
            var attachment = state.Attachment;
            var mask = attachment as ClippingAttachment;
            if (mask != null)
            {
                clipping.ClipStart(skeleton, slot, mask);
                return;
            }
            var drawable = attachment as IHasSequence;
            if (drawable == null) return;
            var tint = state.GetColor();
            if (tint.a <= 0) return;
            var sequence = drawable.Sequence;
            int index = sequence.ResolveIndex(state);
            var region = (AtlasRegion)sequence.GetRegion(index);
            float[] uv = sequence.GetUVs(index);
            if (vertices.Length < uv.Length) vertices = new float[uv.Length];
            var part = attachment as MeshAttachment;
            int[] indices;
            Color32F color;
            if (part != null)
            {
                part.ComputeWorldVertices(skeleton, slot, vertices);
                indices = part.Triangles;
                color = part.GetColor();
            }
            else
            {
                var quad = (RegionAttachment)attachment;
                quad.ComputeWorldVertices(slot, quad.GetOffsets(state), vertices, 0, 2);
                indices = Quad;
                color = quad.GetColor();
            }
            mesh.TextureIndex = textureOffset + (int)region.page.rendererObject;
            mesh.Alpha = tint.a * color.a;
            mesh.Red = tint.r * color.r;
            mesh.Green = tint.g * color.g;
            mesh.Blue = tint.b * color.b;
            var blend = slot.Data.BlendMode;
            mesh.Flags = (byte)(blend == BlendMode.Additive ? 1 : blend == BlendMode.Multiply ? 2 : 0);
            mesh.ScreenBlend = blend == BlendMode.Screen;
            if (clipping.IsClipping && clipping.ClipTriangles(vertices, indices, indices.Length, uv))
            {
                CopyMesh(mesh, clipping.ClippedVertices.Items, clipping.ClippedUVs.Items, clipping.ClippedVertices.Count,
                    clipping.ClippedTriangles.Items, clipping.ClippedTriangles.Count);
            }
            else CopyMesh(mesh, vertices, uv, uv.Length, indices, indices.Length);
        }

        private static void CopyMesh(Mesh mesh, float[] xy, float[] uv, int length, int[] indices, int count)
        {
            if (mesh.Points == null || mesh.Points.Length != length)
            {
                mesh.Points = new float[length];
                mesh.UV = new float[length];
            }
            Array.Copy(xy, mesh.Points, length);
            Array.Copy(uv, mesh.UV, length);
            if (mesh.Indices == null || mesh.Indices.Length != count) mesh.Indices = new short[count];
            for (int i = 0; i < count; i++)
            {
                int index = indices[i];
                if ((uint)index >= length / 2 || index > ushort.MaxValue)
                    throw new InvalidDataException("Spine 网格的顶点索引无效。");
                mesh.Indices[i] = unchecked((short)index);
            }
        }

        public override void Dispose() { }
    }
#endif
}
