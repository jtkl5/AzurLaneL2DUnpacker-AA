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
            CancellationToken stop, IProgress<string> progress)
        {
            var config = AppConfig.Load();
            if (!config.ExperimentalAiTextures || config.Waifu2xPath != engine)
                throw new InvalidOperationException("实验设置已变更，请重新打开预览。");
            var error = Validate(engine);
            if (error != null) throw new InvalidOperationException(error);
            if (scale != 2 && scale != 4) throw new ArgumentOutOfRangeException("scale");
            if (limit <= 0) throw new InvalidOperationException("当前显卡不支持贴图增强。");
            var helper = Path.Combine(AppPaths.BaseDir, "tools", "AiUpscale", "make_textures_ai.py");
            if (!File.Exists(helper) || !File.Exists(AppPaths.PaintingRuntimePath))
                throw new FileNotFoundException("缺少贴图工具，请恢复 tools 下的 AiUpscale 和 PaintingRuntime。");
            var psi = new ProcessStartInfo(AppPaths.PaintingRuntimePath,
                "-B -u -X utf8 " + Extractor.QuoteArg(helper) + " --interactive --model " + Extractor.QuoteArg(model)
                + " --engine " + Extractor.QuoteArg(engine) + " --scale " + scale + " --max-size " + Math.Min(limit,16384))
            {
                WorkingDirectory = AppPaths.BaseDir, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            stop.ThrowIfCancellationRequested();
            using (var p = Process.Start(psi))
            using (stop.Register(delegate {
                try { p.StandardInput.Close(); } catch (IOException) { }
            }))
            {
                var errors = p.StandardError.ReadToEndAsync();
                string line, last = "";
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    if (line.Length > 0) last = line;
                    if (line.StartsWith("超分 ") || line.StartsWith("跳过 ")) progress.Report(line);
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
            if (!cfg.ExperimentalAiTextures) return;
            var engine = cfg.Waifu2xPath;
            string error = ExperimentalAi.Validate(engine);
            if (error != null)
                items.Add(new ToolStripMenuItem("仅使用已有 AI 贴图 · 在设置中配置引擎") { Enabled = false });
            else
                foreach (int scale in new[] { 2, 4 })
                    items.Add("生成 " + scale + "× AI 贴图…", null, delegate { GenerateAi(engine, scale); });
            items.Add(new ToolStripSeparator());
        }

        private void GenerateAi(string engine, int scale)
        {
            var prompt = "将运行你选择的本地程序\n" + engine + "\n\n为 " + Path.GetFileName(modelPath) +
                " 生成 " + scale + "× 贴图，保存到模型旁的 textures_ai 文件夹。已有文件会跳过。"
                + (scale == 4 ? "\n4× 可能占用数 GB 内存和显存。" : "") + "\n\n确认信任该程序并开始生成？";
            if (MessageBox.Show(this, prompt, "离线 AI 贴图 · 实验性功能", MessageBoxButtons.OKCancel,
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
                    try { await Task.Run(() => ExperimentalAi.Generate(engine, modelPath, scale, limit, stop.Token, progress)); }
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
            else ShowNotice("贴图已就绪，在设置中开启「Live2D 细节增强」后重新打开预览");
        }
    }
}
