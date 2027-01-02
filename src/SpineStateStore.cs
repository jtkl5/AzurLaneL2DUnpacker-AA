using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace AzurLaneL2D
{
    internal sealed class SpineSavedState
    {
        public string Idle { get; set; }
        public string Skin { get; set; }
    }

    internal static class SpineStateStore
    {
        private static readonly object Sync = new object();
        private static string FileName
        {
            get
            {
                string file = Environment.GetEnvironmentVariable("AZURLANE_SPINE_STATE");
                return string.IsNullOrWhiteSpace(file) ? Path.Combine(AppPaths.BaseDir, "data", "spine-state.json") : Path.GetFullPath(file);
            }
        }

        private static Dictionary<string, SpineSavedState> Read(string file)
        {
            if (File.Exists(file))
            {
                try
                {
                    var data = new JavaScriptSerializer().Deserialize<Dictionary<string, SpineSavedState>>(File.ReadAllText(file));
                    if (data != null) return data;
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
            return new Dictionary<string, SpineSavedState>();
        }

        internal static SpineSavedState Load(string key)
        {
            lock (Sync)
            {
                SpineSavedState state;
                return Read(FileName).TryGetValue(key.ToLowerInvariant(), out state) ? state : null;
            }
        }

        internal static void Save(string key, SpineSavedState state)
        {
            lock (Sync)
            {
                string file = FileName;
                if (AppUtil.IsSameOrInside(file, AppPaths.DefaultOutputDir)) throw new IOException("状态文件不能写入解包目录");
                var data = Read(file);
                key = key.ToLowerInvariant();
                if (state != null) data[key] = state;
                else if (!data.Remove(key)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, new JavaScriptSerializer().Serialize(data));
                    if (File.Exists(file)) File.Replace(temp, file, null);
                    else File.Move(temp, file);
                }
                finally { File.Delete(temp); }
            }
        }
    }
}
