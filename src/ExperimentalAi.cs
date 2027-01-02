using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    internal static class ExperimentalAi
    {
        internal const string FileName = "waifu2x-ncnn-vulkan.exe";
        internal const string DownloadUrl = "https://github.com/nihui/waifu2x-ncnn-vulkan/releases/download/20250915/waifu2x-ncnn-vulkan-20250915-windows.zip";


        internal const string RealCuganFileName = "realcugan-ncnn-vulkan.exe";
        internal const string RealEsrganFileName = "realesrgan-ncnn-vulkan.exe";

        internal static string ResolveRealCugan(AppConfig cfg)
        {
            return string.IsNullOrWhiteSpace(cfg.RealCuganPath) ? AppPaths.BundledRealCuganPath : cfg.RealCuganPath;
        }

        internal static string ResolveRealEsrgan(AppConfig cfg)
        {
            return string.IsNullOrWhiteSpace(cfg.RealEsrganPath) ? AppPaths.BundledRealEsrganPath : cfg.RealEsrganPath;
        }

        private static string CheckModels(string path, string file, string directory, params string[] models)
        {
            if (!File.Exists(path) || path.Length < 4 || path[1] != ':' || path[2] != '\\' ||
                !file.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase))
                return "找不到本地引擎 " + file + "。";
            foreach (string model in models)
                foreach (string ext in new[] { ".bin", ".param" })
                    if (!File.Exists(Path.Combine(Path.GetDirectoryName(path), directory, model + ext)))
                        return "缺少模型 " + directory + "/" + model + ext + "。";
            return null;
        }

        internal static string ValidateRealCugan(string path)
        {
            string error = CheckModels(path, RealCuganFileName, "models-se", "up4x-conservative");
            if (error != null || HasProModel(path)) return error;
            return CheckModels(path, RealCuganFileName, "models-se", "up2x-conservative") == null
                ? null : "缺少 models-pro 或 models-se 中的 up2x-conservative 模型。";
        }

        internal static bool HasProModel(string path)
        {
            return CheckModels(path, RealCuganFileName, "models-pro", "up2x-conservative") == null;
        }

        internal static string ValidateRealEsrgan(string path)
        {
            return CheckModels(path, RealEsrganFileName, "models", "realesrgan-x4plus-anime");
        }

        internal static string Validate(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 4 || path[1] != ':' || path[2] != '\\' ||
                !File.Exists(path) || !FileName.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase))
                return "请在设置中选择本地的 " + FileName + "。";
            string dir = Path.Combine(Path.GetDirectoryName(path), "models-cunet");
            foreach (string model in new[] { "noise0_scale2.0x_model", "scale2.0x_model" })
                if (!File.Exists(Path.Combine(dir, model + ".bin")) || !File.Exists(Path.Combine(dir, model + ".param")))
                    return "缺少 models-cunet 模型，请完整解压官方 Windows 压缩包。";
            return null;
        }

        internal static void Generate(string engine, string model, int scale, int limit,
            CancellationToken stop, IProgress<string> progress, string engineType)
        {
            var config = AppConfig.Load();
            bool cugan = engineType == "realcugan", anime = engineType == "realesrgan";
            if (!cugan && !anime && engineType != "waifu2x") throw new ArgumentException("engineType");
            if (cugan ? ResolveRealCugan(config) != engine
                : anime ? !config.ExperimentalRealEsrgan || ResolveRealEsrgan(config) != engine
                        : !config.ExperimentalAiTextures || config.Waifu2xPath != engine)
                throw new InvalidOperationException("引擎设置已变更，请重新打开预览。");
            var error = cugan ? ValidateRealCugan(engine) : anime ? ValidateRealEsrgan(engine) : Validate(engine);
            if (error != null) throw new InvalidOperationException(error);
            if (scale != 2 && scale != 4) throw new ArgumentOutOfRangeException("scale");
            if (limit <= 0) throw new InvalidOperationException("当前显卡不支持贴图增强。");
            Run("make_textures_ai.py", "--model " + Extractor.QuoteArg(model)
                + " --engine " + Extractor.QuoteArg(engine) + " --scale " + scale + " --max-size " + Math.Min(limit,16384)
                + " --engine-type " + engineType + (cugan ? " --noise -1" : ""), stop, progress);
        }

        internal static void GeneratePaintingAi(string engineType, string enginePath, string inputPng,
            string outputPng, int scale, string facesInDir, string facesOutDir, int maxSize,
            CancellationToken stop, IProgress<string> progress)
        {
            if (engineType != "realcugan" && engineType != "realesrgan") throw new ArgumentException("engineType");
            string error = engineType == "realcugan" ? ValidateRealCugan(enginePath) : ValidateRealEsrgan(enginePath);
            if (error != null) throw new InvalidOperationException(error);
            string args = "--engine-type " + engineType + " --engine " + Extractor.QuoteArg(enginePath)
                + " --input " + Extractor.QuoteArg(inputPng) + " --output " + Extractor.QuoteArg(outputPng)
                + " --scale " + scale + " --max-size " + maxSize;
            if (Directory.Exists(facesInDir))
                args += " --faces-dir " + Extractor.QuoteArg(facesInDir) + " --faces-out " + Extractor.QuoteArg(facesOutDir);
            Run("upscale_painting.py", args, stop, progress);
        }

        private static void Run(string script, string args, CancellationToken stop, IProgress<string> progress)
        {
            var helper = Path.Combine(AppPaths.BaseDir, "tools", "AiUpscale", script);
            if (!File.Exists(helper) || !File.Exists(AppPaths.PaintingRuntimePath))
                throw new FileNotFoundException("缺少贴图工具，请恢复 tools 下的 AiUpscale 和 PaintingRuntime。");
            var psi = new ProcessStartInfo(AppPaths.PaintingRuntimePath,
                "-B -u -X utf8 " + Extractor.QuoteArg(helper) + " --interactive " + args)
            {
                WorkingDirectory = AppPaths.BaseDir, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            stop.ThrowIfCancellationRequested();
            using (var p = Process.Start(psi))
            using (stop.Register(delegate {
                try { p.StandardInput.Close(); } catch (IOException) { } catch (InvalidOperationException) { }
            }))
            {
                var errors = p.StandardError.ReadToEndAsync();
                string line, last = "";
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    if (line.Length > 0) last = line;
                    if (progress != null && (line.StartsWith("进度 ") || line.StartsWith("超分 ") || line.StartsWith("跳过 "))) progress.Report(line);
                }
                p.WaitForExit();
                stop.ThrowIfCancellationRequested();
                if (p.ExitCode != 0)
                {
                    var message = errors.Result.Trim();
                    if (message.Length == 0) message = last;
                    if (message.Length > 500) message = message.Substring(message.Length - 500);
                    throw new InvalidOperationException(message.Length == 0 ? "引擎运行失败，请检查驱动和可用空间。" : message);
                }
            }
        }
    }

    internal sealed partial class LivePreviewForm
    {
        private void AddAiCommands(ToolStripItemCollection items)
        {
            var cfg = AppConfig.Load();
            string cugan = ExperimentalAi.ResolveRealCugan(cfg);
            if (ExperimentalAi.ValidateRealCugan(cugan) == null)
            {
                string name = ExperimentalAi.HasProModel(cugan) ? "Real-CUGAN Pro" : "Real-CUGAN";
                items.Add(name + " 2× AI 贴图（推荐）…", null, delegate { GenerateAi(cugan, 2, "realcugan", name); });
                items.Add("Real-CUGAN 4× AI 贴图…", null, delegate { GenerateAi(cugan, 4, "realcugan", "Real-CUGAN"); });
                items.Add(new ToolStripSeparator());
            }
            if (cfg.ExperimentalRealEsrgan)
            {
                string path = ExperimentalAi.ResolveRealEsrgan(cfg);
                string issue = ExperimentalAi.ValidateRealEsrgan(path);
                if (issue != null)
                    items.Add(new ToolStripMenuItem(issue + " 请检查设置") { Enabled = false });
                else
                    foreach (int scale in new[] { 2, 4 })
                        items.Add("Real-ESRGAN Anime 6B " + scale + "× AI 贴图…", null, delegate { GenerateAi(path, scale, "realesrgan", "Real-ESRGAN Anime 6B"); });
                items.Add(new ToolStripSeparator());
            }
            if (!cfg.ExperimentalAiTextures) return;
            var engine = cfg.Waifu2xPath;
            string error = ExperimentalAi.Validate(engine);
            if (error != null)
                items.Add(new ToolStripMenuItem("仅使用已有 AI 贴图 · 在设置中配置引擎") { Enabled = false });
            else
                foreach (int scale in new[] { 2, 4 })
                    items.Add("Waifu2x " + scale + "× AI 贴图…", null, delegate { GenerateAi(engine, scale, "waifu2x", "Waifu2x"); });
            items.Add(new ToolStripSeparator());
        }

        private void GenerateAi(string engine, int scale, string engineType, string name)
        {
            var prompt = "将运行 " + name + "\n" + engine + "\n\n为 " + Path.GetFileName(modelPath) +
                " 生成 " + scale + "× 贴图，保存到模型旁的 textures_ai 文件夹。已有文件会跳过。"
                + (scale == 4 ? "\n4× 可能占用数 GB 内存和显存。" : "") + "\n\n确认信任该程序并开始生成？";
            if (MessageBox.Show(this, prompt, "离线 AI 贴图 · " + name, MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            bool resume = playing;
            Play(false);
            int limit = surface.AtlasLimit;
            Exception failure = null;
            bool done = false;
            using (var stop = new CancellationTokenSource())
            using (var dialog = new Form { Text = "生成 " + scale + "× AI 贴图", StartPosition = FormStartPosition.CenterParent,
                AutoScaleMode = AutoScaleMode.None, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false,
                MinimizeBox = false, Font = Font, BackColor = UiTheme.Card })
            {
                UiTheme.FitWindow(dialog, 440, 120, 440, 120, false);
                var info = new Label { Text = "正在检查贴图…", Dock = DockStyle.Top, Height = PreviewTheme.Px(dialog, 60),
                    TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true };
                var cancel = UiTheme.MakeButton("取消", false, 90, 30);
                cancel.Location = new Point((PreviewTheme.Px(dialog, 440) - cancel.Width) / 2, PreviewTheme.Px(dialog, 72));
                dialog.Controls.AddRange(new Control[] { info, cancel });
                cancel.Click += delegate { dialog.Close(); };
                dialog.FormClosing += delegate(object sender, FormClosingEventArgs e) {
                    if (done) return;
                    e.Cancel = true;
                    cancel.Enabled = false;
                    info.Text = "正在停止，保留已完成的贴图…";
                    stop.Cancel();
                };
                dialog.Shown += async delegate {
                    var progress = new Progress<string>(line => {
                        if (!done && !stop.IsCancellationRequested) info.Text = line;
                    });
                    try { await Task.Run(() => ExperimentalAi.Generate(engine, modelPath, scale, limit, stop.Token, progress, engineType)); }
                    catch (Exception ex) { failure = ex; }
                    finally { done = true; dialog.Close(); }
                };
                dialog.ShowDialog(this);
            }
            if (resume) Play(true);
            if (failure is OperationCanceledException) ShowNotice("已取消生成，保留已完成的贴图");
            else if (failure != null) MessageBox.Show(this, failure.Message, "生成未完成");
            else if (surface.Quality == PictureQuality.Ultra)
            {
                surface.RestoreOriginalTextures();
                surface.Invalidate();
                ShowNotice("正在重新加载增强贴图…");
            }
            else ShowNotice("贴图已就绪，在设置中开启「Live2D 细节增强」即可生效");
        }
    }
}
