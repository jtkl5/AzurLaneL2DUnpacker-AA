using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    internal sealed class ImageCandidate
    {
        public string name { get; set; }
        public string[] keys { get; set; }
        public string[] images { get; set; }
        public int count { get; set; }
        HashSet<string> assets;

        internal bool Matches(ModelInfo model)
        {
            if (assets == null) assets = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
            var variants = model.Spine != null ? new[] { model.Live2D, model.Spine } : model.Forms ?? new[] { model };
            foreach (var variant in variants)
            {
                string key = variant.AssetName;
                int suffix = key.LastIndexOf("_face_", StringComparison.OrdinalIgnoreCase);
                if (variant.Kind == "face" && suffix > 0) key = key.Substring(0, suffix);
                if (assets.Contains(key) || assets.Contains(SkinChoice.BaseKey(key))) return true;
            }
            return false;
        }
    }

    internal sealed class ImageSearch
    {
        public bool uncertain { get; set; }
        public string error { get; set; }
        public ImageCandidate[] results { get; set; }

        static readonly string Tool = Path.Combine(AppPaths.BaseDir, "tools", "CharacterSearch");
        static readonly string Python = Path.Combine(Tool, "runtime", "python.exe");
        static readonly string Script = Path.Combine(Tool, "search.py");
        static readonly string Data = Path.Combine(AppPaths.BaseDir, "CharacterSearch");
        internal const string Setup = "请参阅 tools\\CharacterSearch\\README.md。";
        const string IndexError = "索引缺失、损坏或版本不匹配，请重新构建。";
        const string ModelError = "请检查本机 CLIP 模型及独立 Python 推理环境。";

        internal static string Missing()
        {
            if (!File.Exists(Python) || !File.Exists(Script)) return "缺少独立查询组件";
            if (!File.Exists(Path.Combine(Data, "model.onnx"))) return "缺少本地模型";
            if (!File.Exists(Path.Combine(Data, "current.txt"))) return "尚未建立索引";
            return null;
        }

        // One short-lived worker per request. No image paths or image files are exchanged.
        internal static ImageSearch Run(Bitmap input, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string missing = Missing();
            if (missing != null) throw new InvalidOperationException(missing + "。" + Setup);
            var start = new ProcessStartInfo(Python, "-I -B -X utf8 " + Extractor.QuoteArg(Script)) {
                WorkingDirectory = Tool, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var worker = new Process { StartInfo = start })
            {
                timeout.CancelAfter(30000);
                if (!worker.Start()) throw new InvalidOperationException(ModelError);
                Action stop = delegate {
                    try { if (!worker.HasExited) worker.Kill(); }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                };
                using (timeout.Token.Register(stop))
                {
                    try
                    {
                        worker.BeginErrorReadLine();
                        var output = worker.StandardOutput.ReadToEndAsync();
                        using (var bytes = new MemoryStream())
                        {
                            input.Save(bytes, ImageFormat.Png);
                            // Write directly to the binary stream, without a text encoding preamble.
                            var stream = worker.StandardInput.BaseStream;
                            bytes.WriteTo(stream);
                            stream.Close();
                        }
                        worker.WaitForExit();
                        string json = output.GetAwaiter().GetResult();
                        if (worker.ExitCode != 0 || string.IsNullOrWhiteSpace(json))
                            throw new InvalidOperationException(ModelError + Setup);
                        var reply = new JavaScriptSerializer().Deserialize<ImageSearch>(json);
                        if (reply.error == "index") throw new InvalidOperationException(IndexError + Setup);
                        if (reply.error == "image") throw new InvalidOperationException("请换一张图片或重新框选。");
                        if (reply.error == "memory") throw new InvalidOperationException("内存不足，请关闭其他程序再试。");
                        if (reply.results == null || reply.results.Length < 1 || reply.results.Length > 5)
                            throw new InvalidOperationException(ModelError + Setup);
                        return reply;
                    }
                    finally
                    {
                        stop();
                        token.ThrowIfCancellationRequested();
                        if (timeout.IsCancellationRequested) throw new TimeoutException("查询超时，请检查组件或重试。");
                    }
                }
            }
        }
    }

    public sealed partial class MainForm
    {
        ImageCandidate imageRole;
        Button clearImageRole;
        Panel normalSearch;
        string beforeImagePath, beforeImageTop;

        Control SearchBox()
        {
            var host = new Panel { Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Height = PreviewTheme.Px(this, 30), Margin = PreviewTheme.Insets(this, 0, 0, 6, 0) };
            normalSearch = Field(_txtSearch, true);
            normalSearch.Dock = DockStyle.Fill;
            clearImageRole = UiTheme.MakeButton("", true, 160, 32);
            clearImageRole.Dock = DockStyle.Fill;
            clearImageRole.Visible = false;
            clearImageRole.Click += delegate { LeaveImageRole(); };
            host.Controls.Add(normalSearch);
            host.Controls.Add(clearImageRole);
            return host;
        }

        void OpenImageSearch()
        {
            using (var dialog = new ImageSearchForm(_allModels))
                if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Selected != null)
                    ShowImageRole(dialog.Selected);
        }

        void ShowImageRole(ImageCandidate role)
        {
            if (!_allModels.Any(role.Matches)) return;
            if (imageRole == null)
            {
                beforeImagePath = ActiveModel == null ? null : ActiveModel.JsonPath;
                beforeImageTop = gallery.TopPath;
            }
            imageRole = role;
            clearImageRole.Text = "以图搜角色 · " + role.name + "  ×";
            _tip.SetToolTip(clearImageRole, role.name + " · 点击恢复上次搜索和筛选");
            normalSearch.Visible = false;
            clearImageRole.Visible = true;
            order.Enabled = _typeFilter.Enabled = filterButton.Enabled = false;
            PopulateModelList();
        }

        void LeaveImageRole()
        {
            if (imageRole == null) return;
            imageRole = null;
            clearImageRole.Visible = false;
            normalSearch.Visible = true;
            order.Enabled = _typeFilter.Enabled = filterButton.Enabled = true;
            restorePath = beforeImagePath;
            restoreTop = beforeImageTop;
            beforeImagePath = beforeImageTop = null;
            PopulateModelList();
        }
    }
}
