using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace AzurLaneL2D
{
    internal sealed class VoiceLibrary
    {
        public readonly string Folder;
        public readonly Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly string suffix;
        private const string OathSuffix = "_ex1100";
        private readonly Dictionary<string, string> oathCues =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal bool Oath;
        internal int OathCount { get { return oathCues.Count; } }

        private VoiceLibrary(string folder, string skinSuffix, string model)
        {
            suffix = skinSuffix ?? "";
            Folder = folder;
            foreach (string path in Directory.GetFiles(folder, "*.wav"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (!AppUtil.IsAsmr(name)) Files[name] = path;
            }
            if (Files.Count == 0) throw new InvalidDataException("没有可播放的 WAV 文件。");
            IndexOathCues(model);
        }

        // Some packs replace individual main lines. Others append a new block
        // after the base character's lines, independent of the costume suffix.
        private void IndexOathCues(string model)
        {
            int lastBase = 0, firstExtra = int.MaxValue;
            foreach (string name in Files.Keys)
            {
                bool extra = name.EndsWith(OathSuffix, StringComparison.OrdinalIgnoreCase);
                string stem = extra ? name.Substring(0, name.Length - OathSuffix.Length) : name;
                if (extra) oathCues[stem] = name;
                int n;
                if (!stem.StartsWith("main_", StringComparison.OrdinalIgnoreCase) ||
                    !int.TryParse(stem.Substring(5), out n) || n < 1 || n > 99) continue;
                if (extra) firstExtra = Math.Min(firstExtra, n);
                else lastBase = Math.Max(lastBase, n);
            }
            if (firstExtra == int.MaxValue) return;
            lastBase = Math.Max(lastBase, VoiceSource.BaseMainCount(model));
            if (lastBase == 0 || firstExtra <= lastBase) return;
            for (int n = firstExtra; n <= 99; n++)
            {
                string name;
                if (!oathCues.TryGetValue("main_" + n, out name)) continue;
                oathCues.Remove("main_" + n);
                oathCues["main_" + (n - lastBase)] = name;
            }
        }

        internal string ForMode(string selected)
        {
            if (string.IsNullOrEmpty(selected)) return Match("login", null);
            foreach (var entry in oathCues)
            {
                string stem = entry.Key;
                if (string.Equals(selected, entry.Value, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(selected, stem + suffix, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(selected, stem, StringComparison.OrdinalIgnoreCase))
                    return Match(stem, null);
            }
            return selected;
        }

        internal static string CueName(string action)
        {
            string cue = action ?? "";
            switch (cue.ToLowerInvariant())
            {
                case "wedding": cue = "propose"; break;
                case "complete": cue = "expedition"; break;
                case "mission": cue = "task"; break;
                case "unlock": cue = "get"; break;
                case "headtouch": case "motou": cue = "touch_head"; break;
                case "touch": case "touch_body": cue = "touch_1"; break;
                case "touch2": case "touch_special": cue = "touch_2"; break;
            }
            return cue;
        }

        public string Match(string action, string requested)
        {
            if (!string.IsNullOrEmpty(requested))
                return Files.ContainsKey(requested) ? requested : null;
            string cue = CueName(action);
            if (cue.Length == 0) return null;
            if (Oath)
            {
                string extra;
                if (oathCues.TryGetValue(cue + suffix, out extra) || oathCues.TryGetValue(action + suffix, out extra) ||
                    oathCues.TryGetValue(cue, out extra) || oathCues.TryGetValue(action, out extra)) return extra;
            }
            foreach (string name in new[] { cue + suffix, action + suffix, cue, action })
                if (!string.IsNullOrEmpty(name) && Files.ContainsKey(name)) return name;
            return null;
        }

        public static VoiceLibrary Load(string model, string source, string previous, bool refresh)
        {
            string suffix = VoiceSource.Suffix(model);
            string folder = Path.GetDirectoryName(model);
            if (!string.IsNullOrEmpty(source) && Directory.Exists(source)) return new VoiceLibrary(source, suffix, model);
            if (!refresh && !string.IsNullOrEmpty(previous) && Directory.Exists(previous) && Directory.GetFiles(previous, "*.wav").Length > 0)
                return new VoiceLibrary(previous, suffix, model);
            string local = Path.Combine(folder, "voice");
            if (!refresh && Directory.Exists(local) && Directory.GetFiles(local, "*.wav").Length > 0)
                return new VoiceLibrary(local, suffix, model);

            string cache = Path.Combine(folder, "VoiceCache");
            Directory.CreateDirectory(cache);
            string package = source ?? VoiceSource.FindPackage(model, cache, out suffix);
            var info = new FileInfo(package);
            string key = Path.GetFileNameWithoutExtension(package) + "-" + info.Length + "-" + info.LastWriteTimeUtc.Ticks;
            string output = Path.Combine(cache, key);
            if (!Directory.Exists(output))
            {
                string stage = Path.Combine(cache, ".decode-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stage);
                try
                {
                    Decode(package, stage);
                    if (Directory.GetFiles(stage, "*.wav").Length == 0)
                        throw new InvalidDataException("语音包没有可播放的条目。");
                    try { Directory.Move(stage, output); }
                    catch (IOException) { if (!Directory.Exists(output)) throw; }
                }
                finally
                {
                    if (Directory.Exists(stage)) Directory.Delete(stage, true);
                }
            }
            return new VoiceLibrary(output, suffix, model);
        }

        private static void Decode(string package, string folder)
        {
            string script = Path.Combine(AppPaths.BaseDir, "tools", "Voice", "extract_voice.py");
            var start = new ProcessStartInfo(AppPaths.PaintingRuntimePath)
            {
                Arguments = "-B -X utf8 " + Extractor.QuoteArg(script) + " " + Extractor.QuoteArg(package) + " " + Extractor.QuoteArg(folder),
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(script),
                RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8, RedirectStandardOutput = true
            };
            using (var process = Process.Start(start))
            {
                var errors = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEndAsync();
                if (!process.WaitForExit(120000))
                {
                    process.Kill();
                    process.WaitForExit();
                    throw new TimeoutException("提取语音超时，请重试。");
                }
                output.Wait();
                if (process.ExitCode != 0)
                {
                    string error = errors.Result.Trim().Split('\n').Last();
                    throw new InvalidDataException("提取语音失败。 " + error);
                }
            }
        }
    }

    // One wave device per preview process. The animation clock controls starts,
    // pauses, jumps and restarts, including clips whose speech starts later.
    internal sealed class VoicePlayer : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            public ushort Format, Channels;
            public int Rate, BytesPerSecond;
            public ushort Alignment, Bits, Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public IntPtr Data;
            public int Length, Recorded;
            public IntPtr User;
            public uint Flags, Loops;
            public IntPtr Next, Reserved;
        }

        [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr handle, int device, ref WaveFormat format,
            IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr handle);
        [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr handle);

        private static readonly int HeaderSize = Marshal.SizeOf(typeof(Header));
        private IntPtr device, header;
        private WaveFormat format;
        private byte[] data, dry;
        private int volume=100;
        internal int Volume
        {
            get { return volume; }
            set
            {
                int next=Math.Max(0,Math.Min(100,value));
                if(volume==next) return;
                volume=next;
                if(data==null) return;
                Stop();
                ApplyVolume(dry,data,volume);
            }
        }
        internal static void ApplyVolume(byte[] input,byte[] output,int percent)
        {
            for(int p=0;p+1<input.Length;p+=2)
            {
                int sample=BitConverter.ToInt16(input,p)*percent/100;
                output[p]=unchecked((byte)sample);
                output[p+1]=unchecked((byte)(sample>>8));
            }
        }
        private GCHandle pinned;
        private bool running, prepared;
        private int duration, delay, lastTime;
        private float[] levels;
        public float EndTime { get { return (duration + delay) / 1000f; } }
        public bool Speaking { get; private set; }
        public float Level { get; private set; }
        public string Cue { get; private set; }

        private static void Check(int code)
        {
            if (code != 0) throw new InvalidOperationException("无法播放语音，请检查音频输出设备。错误码 " + code);
        }

        public void Open(string cue, string file, int delayMs)
        {
            Dispose();
            ReadWave(file);
            dry=(byte[])data.Clone();
            if(volume!=100) ApplyVolume(dry,data,volume);
            Check(waveOutOpen(out device, -1, ref format, IntPtr.Zero, IntPtr.Zero, 0));
            pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
            header = Marshal.AllocHGlobal(HeaderSize);
            Cue = cue;
            delay = delayMs;
            duration = (int)(data.Length * 1000L / format.BytesPerSecond);
        }

        private void Stop()
        {
            if (!prepared) return;
            waveOutReset(device);
            waveOutUnprepareHeader(device, header, HeaderSize);
            running = prepared = false;
        }

        public void Sync(double seconds, bool play, bool jump)
        {
            if (device == IntPtr.Zero) return;
            int time = (int)(seconds * 1000) - delay;
            Speaking = time >= 0 && time < duration;
            bool shouldPlay = Speaking && play && volume>0;
            if (running && (!shouldPlay || jump || time < lastTime))
            {
                Stop();
            }
            if (shouldPlay && !running)
            {
                int offset = (int)((long)time * format.Rate / 1000) * format.Alignment;
                var buffer = new Header { Data = IntPtr.Add(pinned.AddrOfPinnedObject(), offset), Length = data.Length - offset };
                Marshal.StructureToPtr(buffer, header, false);
                Check(waveOutPrepareHeader(device, header, HeaderSize));
                prepared = true;
                Check(waveOutWrite(device, header, HeaderSize));
                running = true;
            }
            lastTime = time;
            Level = Speaking && levels != null && time / 30 < levels.Length ? levels[time / 30] : -1;
        }

        private void ReadWave(string file)
        {
            using (var wav = new BinaryReader(File.OpenRead(file)))
            {
                var stream = wav.BaseStream;
                stream.Position = 12;
                format = new WaveFormat();
                while (stream.Position + 8 <= stream.Length)
                {
                    string name = Encoding.ASCII.GetString(wav.ReadBytes(4));
                    int size = wav.ReadInt32();
                    if (size < 0 || size > stream.Length - stream.Position) break;
                    long next = stream.Position + size + (size & 1);
                    if (name == "fmt " && size >= 16)
                    {
                        format.Format = wav.ReadUInt16();
                        format.Channels = wav.ReadUInt16();
                        format.Rate = wav.ReadInt32();
                        format.BytesPerSecond = wav.ReadInt32();
                        format.Alignment = wav.ReadUInt16();
                        format.Bits = wav.ReadUInt16();
                    }
                    if (name == "data" && size > 0 && size <= 64000000 && format.Format == 1 &&
                        format.Channels >= 1 && format.Channels <= 2 && format.Rate >= 8000 && format.Rate <= 192000 &&
                        format.Bits == 16 && format.Alignment == format.Channels * 2 &&
                        format.BytesPerSecond == format.Rate * format.Alignment && size % format.Alignment == 0)
                    {
                        data = wav.ReadBytes(size);
                        int step = (int)(format.BytesPerSecond * 0.03) & ~1;
                        levels = new float[(size + step - 1) / step];
                        for (int i = 0; i < levels.Length; i++)
                        {
                            double energy = 0;
                            int end = Math.Min((i + 1) * step, size);
                            for (int p = i * step; p + 1 < end; p += 2)
                            {
                                int sample = BitConverter.ToInt16(data, p);
                                energy += sample * sample;
                            }
                            levels[i] = (float)Math.Min(1, Math.Sqrt(energy * 2 / step) / 5000.0);
                        }
                        return;
                    }
                    stream.Position = next;
                }
            }
            throw new InvalidDataException("请选择单声道或双声道的 PCM 16 位 WAV 语音。");
        }

        public void Dispose()
        {
            Stop();
            if (device != IntPtr.Zero) waveOutClose(device);
            if (header != IntPtr.Zero) Marshal.FreeHGlobal(header);
            device = header = IntPtr.Zero;
            if (pinned.IsAllocated) pinned.Free();
            data = dry = null;
            levels = null;
            Speaking = false;
            Cue = null;
            Level = -1;
        }
    }
}
