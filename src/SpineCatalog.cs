using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AzurLaneL2D
{
    internal sealed class SpineDocument
    {
        public int SchemaVersion { get; set; }
        public int SkinCount { get; set; }
        public int RuleCount { get; set; }
        public string Sha256 { get; set; }
        public Dictionary<string,SpineSkinEntry> Entries { get; set; }
    }

    internal sealed class SpineSkinEntry
    {
        public string DefaultSkin { get; set; }
        public string HxIdle { get; set; }
        public int DragType { get; set; }
        public bool LockLayer { get; set; }
        public string[] HitAreas { get; set; }
        public string[] ReplaceWord { get; set; }
        public string[] ListActions { get; set; }
        public SpineRule[] Rules { get; set; }
        public SpineActionGate[] ActionEnable { get; set; }
        public SpineMultipleFace MultipleFace { get; set; }
    }

    internal sealed class SpineRule
    {
        public string Hit { get; set; }
        public string SkinChange { get; set; }
        public string ActionCv { get; set; }
        public string[] Idles { get; set; }
        public string[] Actions { get; set; }
        public string[] ChangeIdles { get; set; }
        public string[] Events { get; set; }
        public string[] Skin { get; set; }
        public bool Click { get; set; }
        public bool IsDefault { get; set; }
        public bool Active { get; set; }
        public bool Fold { get; set; }
        public int Favor { get; set; }
    }

    internal sealed class SpineActionGate
    {
        public string Name { get; set; }
        public string[] Ignore { get; set; }
    }

    internal sealed class SpineMultipleFace
    {
        public string[] Names { get; set; }
        public SpineFaceOffset[] Offsets { get; set; }
    }

    internal sealed class SpineFaceOffset
    {
        public string Idle { get; set; }
        public int Offset { get; set; }
    }

    internal sealed class SpineMeta
    {
        public int SchemaVersion { get; set; }
        public SpineHotspotMeta[] Hotspots { get; set; }
    }

    internal sealed class SpineHotspotMeta
    {
        public string Name { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
    }

    internal static class SpineCatalog
    {
        private static readonly object Sync = new object();
        private static string loaded;
        private static DateTime stamp;
        private static SpineDocument document;
        internal static string Status { get; private set; }

        // The generator emits compact, sorted UTF-8. Hash these bytes directly
        // to avoid framework-specific escaping and floating point formatting.
        private static SpineDocument Read(string path)
        {
            if (new FileInfo(path).Length > 8388608) throw new InvalidDataException("目录过大");
            string text = File.ReadAllText(path, new UTF8Encoding(false, true)).Trim();
            var doc = new JavaScriptSerializer { MaxJsonLength = 8388608 }.Deserialize<SpineDocument>(text);
            if (doc.SchemaVersion != 1 || doc.Entries.Count != doc.SkinCount || doc.Sha256.Length != 64)
                throw new InvalidDataException("目录格式错误");
            string field = "\"Sha256\":\"" + doc.Sha256 + "\",";
            int index = text.IndexOf(field, StringComparison.Ordinal);
            if (index < 0) throw new InvalidDataException("缺少摘要");
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text.Remove(index, field.Length)));
                if (!BitConverter.ToString(hash).Replace("-", "").Equals(doc.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("目录摘要不符");
            }
            foreach (var e in doc.Entries.Values)
            {
                if (e.HitAreas == null || e.ListActions == null || e.ActionEnable.Any(g => g.Ignore == null) ||
                    e.MultipleFace.Offsets.Any(o => o == null) || e.Rules.Any(r => r.Idles == null ||
                    r.Actions == null || r.ChangeIdles == null || r.Skin == null || r.Events == null))
                    throw new InvalidDataException("目录字段不完整");
            }
            return doc;
        }

        internal static SpineSkinEntry Get(string skinKey)
        {
            lock (Sync)
            {
                string path = Environment.GetEnvironmentVariable("AZURLANE_SPINE_CATALOG");
                if (string.IsNullOrWhiteSpace(path)) path = Path.Combine(AppPaths.BaseDir, "data", "spine-catalog.json");
                try
                {
                    var time = File.GetLastWriteTimeUtc(path);
                    if (path != loaded || stamp != time)
                    {
                        loaded = path;
                        stamp = time;
                        document = null;
                        document = Read(path);
                        Status = "OK";
                    }
                    if (document == null || string.IsNullOrEmpty(skinKey)) return null;
                    string key = skinKey.ToLowerInvariant();
                    SpineSkinEntry entry;
                    if (!document.Entries.TryGetValue(key, out entry) && key.EndsWith("_hx"))
                        document.Entries.TryGetValue(key.Substring(0, key.Length - 3), out entry);
                    return entry;
                }
                catch (Exception error) { Status = error.Message; return null; }
            }
        }
    }
}
