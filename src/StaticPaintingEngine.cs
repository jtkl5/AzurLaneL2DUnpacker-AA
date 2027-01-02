using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AzurLaneL2D
{
    internal sealed class PaintingSpot
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
        public override string ToString() { return Name ?? Id; }
        internal RectangleF At(float x, float y)
        {
            return new RectangleF(Math.Max(0, Math.Min(1-Width, x-Width/2)),
                Math.Max(0, Math.Min(1-Height, y-Height/2)), Width, Height);
        }

        internal RectangleF Box { get { return new RectangleF(X, Y, Width, Height); } }
        internal bool Valid
        {
            get { return !string.IsNullOrEmpty(Id) && X >= 0 && Y >= 0 && Width > 0 && Height > 0 &&
                X + Width <= 1.00001 && Y + Height <= 1.00001; }
        }
    }

    internal sealed class PaintingMeta
    {
        public int SchemaVersion { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public Rectangle FaceRect { get; set; }
        public string DefaultFace { get; set; }
        public string[] Faces { get; set; }
        public PaintingSpot[] Hotspots { get; set; }
    }

    internal sealed class StaticPaintingEngine : IDisposable
    {
        internal readonly string FileName, Key, VoicePath, Pair;
        internal readonly int BaseWidth, BaseHeight;
        internal RectangleF FaceNorm;
        private readonly Bitmap original;
        private readonly string cacheDir;
        internal Bitmap Image { get; private set; }
        internal string UpscaleMode { get; private set; }

        private static string SafeCacheKey(string path)
        {
            var file = new FileInfo(path);
            string key = file.FullName.ToUpperInvariant() + "|" + file.Length + "|" + file.LastWriteTimeUtc.Ticks;
            string stem = Regex.Replace(Path.GetFileNameWithoutExtension(path), @"[^\w.-]", "_");
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return stem.Substring(0, Math.Min(60, stem.Length)) + "_" +
                    BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key)), 0, 10).Replace("-", "");
        }

        internal string GetUpscaleDir() { return cacheDir; }
        private string CachePath(string mode, string suffix)
        {
            if (mode != "realcugan_pro_2x" && mode != "realcugan_2x" && mode != "realcugan_4x" && mode != "realesrgan_anime")
                throw new ArgumentException("mode");
            return Path.Combine(cacheDir, mode + suffix);
        }
        internal string GetUpscalePngPath(string mode) { return CachePath(mode, ".png"); }
        internal string GetUpscaleFacesDir(string mode) { return CachePath(mode, "_faces"); }
        internal bool HasUpscaleCache(string mode) { return File.Exists(GetUpscalePngPath(mode)); }

        private Bitmap ReadFace(string id, string mode)
        {
            if (id == "") return null;
            if (mode != "" && patches.Contains(id))
            {
                string path = Path.Combine(GetUpscaleFacesDir(mode), id + ".png");
                if (File.Exists(path))
                {
                    try { return Snapshot(path); }
                    catch (ArgumentException) { }
                    catch (IOException) { }
                }
            }
            return Snapshot(Faces[id]);
        }

        internal void ApplyUpscale(string mode)
        {
            if (mode == UpscaleMode) return;
            Bitmap next = mode == "" ? original : Snapshot(GetUpscalePngPath(mode));
            Bitmap face;
            try { face = ReadFace(Current, mode); }
            catch { if (next != original) next.Dispose(); throw; }
            ClearPreviews();
            if (Image != original) Image.Dispose();
            if (Face != null) Face.Dispose();
            Image = next;
            Face = face;
            UpscaleMode = mode;
        }

        internal void ClearUpscaleCache()
        {
            ApplyUpscale("");
            if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, true);
        }
        internal readonly List<PaintingSpot> Spots = new List<PaintingSpot>();
        internal readonly Dictionary<string, string> Faces = new Dictionary<string, string>();
        internal Rectangle FaceRect;
        internal Bitmap Face;
        private Bitmap scaled;
        private readonly List<PointF> defaults = new List<PointF>();

        private void ClearPreviews()
        {
            if (scaled!=null) scaled.Dispose();
            scaled=null;
        }

        internal Bitmap Preview(int width)
        {
            if (width<=0 || width>=Image.Width)
            {
                ClearPreviews();
                return Image;
            }
            if (scaled==null || scaled.Width!=width)
            {
                ClearPreviews();
                var next = new Bitmap(width, Math.Max(1,(int)((long)width*Image.Height/Image.Width)), PixelFormat.Format32bppArgb);
                try
                {
                    using (var g=Graphics.FromImage(next))
                    {
                        g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        g.DrawImage(Image, new Rectangle(Point.Empty,next.Size));
                    }
                    scaled=next;
                }
                catch { next.Dispose(); throw; }
            }
            return scaled;
        }
        internal bool Patch, Locked, Legacy;
        internal string Current = "", Default = "";
        private readonly string preferences;
        private readonly HashSet<string> patches = new HashSet<string>();
        private int bodyIndex;
        internal double Changed = -10, ShakeStart = -10, ReturnAt = double.MaxValue;

        private static Bitmap Snapshot(string path)
        {
            using (var stream = new MemoryStream(File.ReadAllBytes(path)))
            using (var source = new Bitmap(stream)) return new Bitmap(source);
        }

        internal StaticPaintingEngine(string path)
        {
            FileName = path;
            string directory = Path.GetDirectoryName(path);
            string stem = Path.GetFileNameWithoutExtension(path);
            Key = Regex.Replace(stem, @"(?i)(_face_.+|_ex|_n)$", "").ToLowerInvariant();
            VoicePath = Path.Combine(directory, Key + ".png");
            string root = Environment.GetEnvironmentVariable("AZURLANE_PAINTING_POSITIONS");
            if (string.IsNullOrWhiteSpace(root)) root=Path.Combine(AppPaths.BaseDir,"data","painting-positions");
            preferences = Path.Combine(root,stem + ".json");
            if (!stem.Contains("_face_"))
                Pair = new[] { Key, Key + "_ex", Key + "_n" }.Select(k => Path.Combine(directory, k + ".png"))
                    .FirstOrDefault(k => !string.Equals(path, k, StringComparison.OrdinalIgnoreCase) && File.Exists(k));
            cacheDir = Path.Combine(AppPaths.PaintingAiCacheDir, SafeCacheKey(path));
            original = Image = Snapshot(path);
            BaseWidth = Image.Width;
            BaseHeight = Image.Height;
            UpscaleMode = "";
            try
            {
                var json = new JavaScriptSerializer();
                var file = Path.ChangeExtension(path, ".painting-meta.json");
                PaintingMeta meta = null;
                if (File.Exists(file))
                {
                    try { meta = json.Deserialize<PaintingMeta>(File.ReadAllText(file)); }
                    catch (Exception) { meta = null; }
                }
                if (meta != null && meta.SchemaVersion == 1 && Image.Width == meta.Width && Image.Height == meta.Height)
                {
                    if (meta.Hotspots != null) Spots.AddRange(meta.Hotspots.Where(z => z != null && z.Valid));
                    FaceRect = meta.FaceRect;
                    FaceNorm = new RectangleF((float)FaceRect.X/meta.Width, (float)FaceRect.Y/meta.Height,
                        (float)FaceRect.Width/meta.Width, (float)FaceRect.Height/meta.Height);
                    string folder = Path.Combine(directory, stem + "_faces");
                    if (FaceRect.Width > 0 && FaceRect.Height > 0 &&
                        new Rectangle(Point.Empty, Image.Size).Contains(FaceRect) && Directory.Exists(folder))
                    {
                        foreach (string png in Directory.GetFiles(folder, "*.png"))
                        {
                            string id = Path.GetFileNameWithoutExtension(png);
                            if (meta.Faces != null && meta.Faces.Length > 0 && !meta.Faces.Contains(id)) continue;
                            Faces[id] = png;
                            patches.Add(id);
                        }
                    }
                    if (meta.DefaultFace != null && Faces.ContainsKey(meta.DefaultFace)) Default = meta.DefaultFace;
                }
                foreach (string fileName in Directory.GetFiles(directory, stem + "_face_*.png"))
                {
                    string id = Path.GetFileNameWithoutExtension(fileName).Substring(stem.Length + 6);
                    if (!Faces.ContainsKey(id)) Faces[id] = fileName;
                }
                Legacy = !Spots.Any(z => z.Id.StartsWith("Touch", StringComparison.Ordinal));
                if (Legacy && !Spots.Any(z => z.Id == "TouchHead"))
                {
                    var box = AlphaBounds(Image);
                    Add("TouchHead", "摸头", box, .5f, .18f);
                    Add("TouchSpecial", "特殊触摸", box, .5f, .38f);
                    Add("TouchBody", "普通触摸", box, .5f, .58f);
                }
                if (!Spots.Any(z => z.Id == "TouchBody"))
                {
                    var special = Spots.FirstOrDefault(z => z.Id == "TouchSpecial");
                    Add("TouchBody", "普通触摸", new RectangleF(0,0,1,1),
                        special == null ? .5f : special.X + special.Width/2,
                        special == null ? .6f : special.Y + special.Height + .11f);
                }
                if (Pair == null) Spots.RemoveAll(z => z.Id == "Drag");
                else if (!Spots.Any(z => z.Id == "Drag")) Add("Drag", "切换形态", new RectangleF(0,0,1,1), .75f, .5f);
                defaults.AddRange(Spots.Select(z=>z.Box.Location));
                if (File.Exists(preferences))
                {
                    try
                    {
                        var saved = json.Deserialize<PaintingSpot[]>(File.ReadAllText(preferences));
                        if (saved!=null) foreach (var z in Spots)
                        {
                            var old=saved.FirstOrDefault(v=>v!=null && v.Id==z.Id && v.Valid);
                            if (old==null) continue;
                            var box=z.At(old.X+old.Width/2,old.Y+old.Height/2);
                            z.X=box.X;
                            z.Y=box.Y;
                        }
                    }
                    catch (Exception) { }
                }
                Select(Default, false, 0);
            }
            catch { Dispose(); throw; }
        }

        internal void RestorePositions()
        {
            if (File.Exists(preferences)) File.Delete(preferences);
            for (int i=0; i<Spots.Count; ++i)
            {
                Spots[i].X=defaults[i].X;
                Spots[i].Y=defaults[i].Y;
            }
        }

        internal void SavePositions()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(preferences));
            string temp = preferences + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, new JavaScriptSerializer().Serialize(Spots));
                if (File.Exists(preferences)) File.Replace(temp, preferences, null);
                else File.Move(temp, preferences);
            }
            finally { File.Delete(temp); }
        }

        private void Add(string id, string name, RectangleF box, float x, float y)
        {
            Spots.Add(new PaintingSpot { Id=id, Name=name, Width=.11f, Height=.115f,
                X=Math.Max(0, Math.Min(.89f, box.X + box.Width*x - .055f)),
                Y=Math.Max(0, Math.Min(.885f, box.Y + box.Height*y - .0575f)) });
        }

        private static unsafe RectangleF AlphaBounds(Bitmap bitmap)
        {
            int w = bitmap.Width, h = bitmap.Height, l = w, t = h, r = 0, b = 0;
            var bits = bitmap.LockBits(new Rectangle(0,0,w,h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y=0; y<h; y++)
                {
                    byte* row = (byte*)bits.Scan0 + y*bits.Stride;
                    for (int x=0; x<w; x++)
                    {
                        if (row[4*x+3] < 32) continue;
                        l=Math.Min(l,x); r=Math.Max(r,x+1);
                        t=Math.Min(t,y); b=y+1;
                    }
                }
            }
            finally { bitmap.UnlockBits(bits); }
            return r > l ? RectangleF.FromLTRB((float)l/w,(float)t/h,(float)r/w,(float)b/h) : new RectangleF(0,0,1,1);
        }

        internal string Voice(string id)
        {
            if (id == "TouchHead") return "headtouch";
            if (id == "TouchSpecial") return "touch2";
            int n = bodyIndex++ % 8;
            if (n > 0 && VoiceSource.Subtitle(VoicePath,"main_" + n + VoiceSource.Suffix(VoicePath)) != null)
                return "main_" + n;
            return "touch";
        }

        internal void Select(string id, bool manual, double now)
        {
            if (!Faces.ContainsKey(id ?? "")) id = "";
            if (id != Current)
            {
                var next = ReadFace(id, UpscaleMode);
                if (Face != null) Face.Dispose();
                Face = next;
                Patch = patches.Contains(id);
                Changed = now;
                Current = id;
            }
            Locked = manual;
        }

        internal void Speak(string cue, bool oath, double now, double duration)
        {
            ShakeStart = now;
            if (Locked) return;
            string face = ExpressionCatalog.GetExpression(Key, cue, oath);
            Select(Faces.ContainsKey(face) ? face : Default, false, now);
            ReturnAt = now + duration + 1.5;
        }

        internal float Alpha(double now)
        {
            if (!Locked && now >= ReturnAt)
            {
                ReturnAt = double.MaxValue;
                Select(Default, false, now);
            }
            return (float)Math.Max(0, Math.Min(1, Math.Min((now-Changed)/.12, Locked ? 1 : (ReturnAt-now)/.12)));
        }

        internal float Shake(double now)
        {
            double t = (now-ShakeStart)/.2;
            return t >= 0 && t < 1 ? (float)(14*Math.Sin(Math.PI*t)) : 0;
        }

        internal static float Breath(double now) { return (float)Math.Sin(now * 2*Math.PI / 2.3); }
        public void Dispose()
        {
            if (Face != null) Face.Dispose();
            ClearPreviews();
            if (Image != original) Image.Dispose();
            original.Dispose();
        }
    }
}
