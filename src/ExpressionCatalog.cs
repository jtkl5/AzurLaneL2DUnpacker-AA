using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AzurLaneL2D
{
    internal sealed class ExpressionEntry
    {
        public string Default { get; set; }
        public Dictionary<string, string> Map { get; set; }
        public Dictionary<string, string[][]> ExMap { get; set; }
    }

    internal sealed class ExpressionDocument
    {
        public int SchemaVersion { get; set; }
        public int EntryCount { get; set; }
        public string Sha256 { get; set; }
        public Dictionary<string, ExpressionEntry> Entries { get; set; }
    }

    internal static class ExpressionCatalog
    {
        private static readonly object Sync = new object();
        private static string loaded;
        private static DateTime stamp;
        private static ExpressionDocument document;
        internal static string Status { get; private set; }

        // The generator emits compact, sorted UTF-8. Hash these bytes directly
        // to avoid framework-specific escaping and floating point formatting.
        private static ExpressionDocument Read(string path)
        {
            if (new FileInfo(path).Length > 8388608) throw new InvalidDataException("目录过大");
            string text = File.ReadAllText(path, new UTF8Encoding(false, true)).Trim();
            var doc = new JavaScriptSerializer { MaxJsonLength = 8388608 }.Deserialize<ExpressionDocument>(text);
            if (doc.SchemaVersion != 1 || doc.Entries.Count != doc.EntryCount || doc.Sha256.Length != 64)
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
            if (doc.Entries.Values.Any(e => e == null || e.Map == null || e.ExMap == null))
                throw new InvalidDataException("表情目录不完整");
            return doc;
        }

        internal static string GetExpression(string paintingKey, string voiceKey, bool oathed)
        {
            lock (Sync)
            {
                string path = Environment.GetEnvironmentVariable("AZURLANE_EXPRESSION_CATALOG");
                if (string.IsNullOrWhiteSpace(path)) path = Path.Combine(AppPaths.BaseDir, "data", "expression-catalog.json");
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
                    ExpressionEntry entry;
                    if (document == null || !document.Entries.TryGetValue(paintingKey.ToLowerInvariant(), out entry)) return "";
                    string key = System.Text.RegularExpressions.Regex.Replace(voiceKey ?? "",
                        @"(?!^(?:main_\d+|touch_[12])$)^(main_\d+|touch_[12]|touch_head|feeling[1-5]|[a-z_]+?)(?:_\d{1,2}|_ex1100)$", "$1");
                    key = VoiceSource.Field(key);
                    string[][] choices;
                    if (oathed && entry.ExMap.TryGetValue(key, out choices))
                        foreach (var pair in choices)
                            if (pair.Length == 2 && pair[0] == "1100" && pair[1] != "") return pair[1];
                    string value;
                    return entry.Map.TryGetValue(key, out value) ? value : entry.Default ?? "";
                }
                catch (Exception error) { Status = error.Message; return ""; }
            }
        }
    }
}
