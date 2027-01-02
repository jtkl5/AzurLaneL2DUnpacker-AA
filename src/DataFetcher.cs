using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace AzurLaneL2D
{
    internal static class DataFetcher
    {
        internal static string ScriptPathOverride = null;
        internal static string ScriptPath
        {
            get { return ScriptPathOverride ?? Path.Combine(AppPaths.BaseDir, "scripts", "fetch-data.ps1"); }
        }

        private static readonly string[] CoreTables = {
            "names.json", "live-catalog.json", "voice-map.json", "ship_skin_words.json", "oath-lines.json"
        };

        internal static bool CanRunScript()
        {
            return File.Exists(ScriptPath) && File.Exists(AppPaths.PaintingRuntimePath);
        }

        internal static List<string> MissingCoreTables()
        {
            var missing = new List<string>();
            foreach (string file in CoreTables)
                if (!File.Exists(Path.Combine(AppPaths.BaseDir, "data", file))) missing.Add(file);
            return missing;
        }

        internal static bool WikiTagsExists()
        {
            return File.Exists(Path.Combine(AppPaths.BaseDir, "data", "wiki-tags.json"));
        }

        internal static bool ShouldPromptOnStartup(AppConfig config)
        {
            return config != null && !config.SkipDataPrompt && CanRunScript() && MissingCoreTables().Count > 0;
        }

        internal static string ResolvePowerShell()
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell", "v1.0", "powershell.exe");
            return File.Exists(path) ? path : "powershell.exe";
        }

        internal static ProcessStartInfo StartInfo(bool includeWiki)
        {
            return new ProcessStartInfo(ResolvePowerShell(), "-NoProfile -ExecutionPolicy Bypass -File " +
                Extractor.QuoteArg(ScriptPath) + (includeWiki ? " -IncludeWikiTags" : "")) {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = AppPaths.BaseDir,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
        }

        // Keep a handle to the descendants even if PowerShell exits before taskkill reaches it.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll")]
        private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
        [DllImport("kernel32.dll")]
        private static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);

        internal static SafeFileHandle TrackTree(Process process)
        {
            var job = CreateJobObject(IntPtr.Zero, null);
            if (!job.IsInvalid && AssignProcessToJobObject(job, process.Handle)) return job;
            job.Dispose();
            return null;
        }

        internal static void StopTree(Process process, SafeFileHandle job)
        {
            try
            {
                if (!process.HasExited)
                {
                    var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                        "/T /F /PID " + process.Id) { UseShellExecute = false, CreateNoWindow = true };
                    using (var killer = Process.Start(info))
                        if (!killer.WaitForExit(5000)) killer.Kill();
                }
            }
            catch (System.ComponentModel.Win32Exception) { }
            catch (InvalidOperationException) { }
            if (job != null) TerminateJobObject(job, 1);
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
        }
    }

    internal sealed class DataFetchDialog : Form
    {
        private readonly Label summary = new Label(), status = new Label();
        private readonly Label wikiNote = new Label();
        private readonly CheckBox wiki = new CheckBox(), skip = new CheckBox();
        private readonly TextBox log = new TextBox();
        private readonly ProgressBar progress = new ProgressBar();
        private readonly Button download = UiTheme.MakeButton("立即下载补齐", true, 132, 34);
        private readonly Button close = UiTheme.MakeButton("关闭", false, 90, 34);
        private readonly Button copy = UiTheme.MakeButton("复制日志", false, 96, 34);
        private Process process;
        private SafeFileHandle job;
        private Task stopping;
        private bool closeAfterStop;

        public bool CompletedSuccessfully { get; private set; }
        public bool DontAskAgain { get; private set; }

        private int Px(int dip) { return PreviewTheme.Px(this, dip); }

        private void SizeAction(Button button)
        {
            button.Width = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty,
                TextFormatFlags.NoPadding).Width + Px(28);
            button.Height = Px(34);
        }

        public DataFetchDialog(bool startupPrompt)
        {
            SuspendLayout();
            SetStyle(PreviewTheme.PaintStyles, true);
            AppBrand.ApplyWindowIcon(this);
            Text = "补齐中文名与语音互动表";
            Font = UiTheme.F(9F, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = MaximizeBox = MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            var area = Screen.PrimaryScreen.WorkingArea;
            var frame = Size - ClientSize;
            int width = Math.Min(Px(600), area.Width - frame.Width);
            var root = new TableLayoutPanel {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 9,
                Padding = new Padding(Px(20), Px(16), Px(20), Px(16)), Margin = Padding.Empty
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 9; i++)
                root.RowStyles.Add(i == 5 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));

            var heading = new Label { Text = "中文名称、Live2D 互动与语音", Font = UiTheme.F(12F, FontStyle.Bold) };
            var gap = new Padding(0, 0, 0, Px(8));
            var source = new Label { Text = "运行 scripts\\fetch-data.ps1，从 GitHub 下载 10 张公开国服 Lua 表（含普通与誓约表情）。\r\n" +
                "来源：raw.githubusercontent.com/AzurLaneTools/AzurLaneLuaScripts\r\n" +
                @"程序将在 data\ 下生成缺失的 JSON 文件，保留已有数据。" };
            foreach (Label label in new[] { heading, summary, source, status })
            {
                label.AutoSize = true;
                label.Dock = DockStyle.Top;
                label.UseMnemonic = false;
                label.Margin = label == source ? new Padding(0, 0, 0, Px(10)) : gap;
                label.MaximumSize = new Size(width - root.Padding.Horizontal, 0);
            }
            root.SizeChanged += delegate {
                int available = root.ClientSize.Width - root.Padding.Horizontal;
                if (available > 0)
                    heading.MaximumSize = summary.MaximumSize = source.MaximumSize = status.MaximumSize = new Size(available, 0);
            };

            var wikiRow = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top, Margin = gap };
            wikiRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            wikiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            wiki.AutoSize = wikiNote.AutoSize = skip.AutoSize = true;
            wiki.Anchor = wikiNote.Anchor = skip.Anchor = AnchorStyles.Left;
            wiki.Margin = wikiNote.Margin = Padding.Empty;
            wikiRow.Controls.Add(wiki, 0, 0);
            wikiRow.Controls.Add(wikiNote, 1, 0);
            skip.Margin = gap;
            skip.Text = "以后不再自动提示（可随时在「工具」菜单中打开）";
            skip.Visible = startupPrompt;
            skip.CheckedChanged += delegate { DontAskAgain = skip.Checked; };

            log.Dock = DockStyle.Fill;
            log.MinimumSize = new Size(0, Px(110));
            log.Margin = new Padding(0, Px(4), 0, Px(10));
            log.Multiline = log.ReadOnly = true;
            log.ScrollBars = ScrollBars.Vertical;
            log.BorderStyle = BorderStyle.FixedSingle;
            log.AccessibleName = "下载日志";
            progress.Dock = DockStyle.Top;
            progress.Margin = gap;
            progress.Height = Px(8);
            progress.MarqueeAnimationSpeed = 0;
            status.Text = "准备就绪，已有文件将保留";
            copy.Visible = false;
            copy.Click += delegate {
                try { Clipboard.SetText(log.Text); }
                catch (ExternalException) { status.Text = "剪贴板正忙，请稍后重试"; }
            };
            download.Click += delegate { RunScript(); };
            if (startupPrompt) close.Text = "暂不下载";
            close.Click += delegate { if (process == null) Close(); else CancelFetch(); };
            AcceptButton = download;
            CancelButton = close;
            close.DialogResult = DialogResult.None;
            var actions = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            foreach (var button in new[] { copy, download, close })
            {
                button.Margin = button == download ? new Padding(0, 0, Px(10), 0) : Padding.Empty;
                button.Anchor = button == copy ? AnchorStyles.Left : AnchorStyles.Right;
                SizeAction(button);
                button.TextChanged += (sender, args) => SizeAction((Button)sender);
            }
            actions.Controls.Add(copy, 0, 0);
            actions.Controls.Add(download, 1, 0);
            actions.Controls.Add(close, 2, 0);
            var rows = new Control[] { heading, summary, source, wikiRow, skip, log, progress, status, actions };
            for (int i = 0; i < rows.Length; i++) root.Controls.Add(rows[i], 0, i);
            Controls.Add(root);
            RefreshSummary();
            ApplyTheme(false);
            root.Width = width;
            int preferred = Math.Max(Px(460), root.PreferredSize.Height + Px(12));
            ClientSize = new Size(width, Math.Min(area.Height - frame.Height, preferred));
            if (ClientSize.Height < preferred)
            {
                AutoScroll = true;
                root.MinimumSize = new Size(0, preferred);
            }
            ResumeLayout(true);
        }

        internal void ApplyTheme(bool dark)
        {
            BackColor = dark ? PreviewTheme.Night : UiTheme.Bg;
            ForeColor = dark ? Color.AliceBlue : UiTheme.TextColor;
            log.BackColor = dark ? PreviewTheme.NightField : UiTheme.Card;
            log.ForeColor = ForeColor;
            status.ForeColor = dark ? Color.LightBlue : UiTheme.Muted;
        }

        private void RefreshSummary()
        {
            var missing = DataFetcher.MissingCoreTables();
            summary.Text = missing.Count == 0 ? "核心数据表均已具备，可按需补齐缺失项"
                : "缺少 " + missing.Count + " 张核心表：" + string.Join("、", missing);
            // Break between filenames, keeping the last two long names together.
            if (missing.Count > 2 && TextRenderer.MeasureText(summary.Text, summary.Font).Width > summary.MaximumSize.Width)
            {
                int split = missing.Count - 2;
                summary.Text = "缺少 " + missing.Count + " 张核心表：" + string.Join("、", missing.GetRange(0, split))
                    + "、\r\n" + string.Join("、", missing.GetRange(split, 2));
            }
            bool present = DataFetcher.WikiTagsExists();
            wiki.Enabled = !present && !CompletedSuccessfully;
            if (present) wiki.Checked = true;
            // Native disabled checkbox text loses contrast on the night background.
            string caption = present ? @"碧蓝 WIKI 角色属性标签已具备（data\wiki-tags.json）"
                : "同时抓取碧蓝 WIKI 角色属性标签（约需数分钟）";
            wiki.AccessibleName = caption;
            wiki.Text = present ? "" : caption;
            wikiNote.Text = caption;
            wikiNote.Visible = present;
        }

        private void AppendLine(string line)
        {
            log.AppendText(line + Environment.NewLine);
            copy.Visible = true;
        }

        private void ReceiveLine(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null || !IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke((Action)delegate { if (!IsDisposed && !Disposing) AppendLine(e.Data); });
            }
            catch (InvalidOperationException) { } // Handle destroyed while posting.
        }

        private async void RunScript()
        {
            if (process != null || CompletedSuccessfully) return;
            bool includeWiki = wiki.Enabled && wiki.Checked && !DataFetcher.WikiTagsExists();
            download.Enabled = wiki.Enabled = false;
            close.Text = "取消";
            status.Text = "正在下载并生成本地数据…";
            progress.Style = ProgressBarStyle.Marquee;
            progress.MarqueeAnimationSpeed = 28;
            stopping = null;
            process = new Process { StartInfo = DataFetcher.StartInfo(includeWiki) };
            process.OutputDataReceived += ReceiveLine;
            process.ErrorDataReceived += ReceiveLine;
            bool started = false;
            try
            {
                started = process.Start();
                job = DataFetcher.TrackTree(process);
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                // The unbounded overload also drains both redirected streams.
                await Task.Run((Action)process.WaitForExit);
                if (stopping != null) await stopping;
                else if (process.ExitCode != 0) AppendLine("脚本退出码 " + process.ExitCode);
                else if (DataFetcher.MissingCoreTables().Count != 0 || (includeWiki && !DataFetcher.WikiTagsExists()))
                    AppendLine("脚本已结束，但仍缺少所选数据。");
                else CompletedSuccessfully = true;
            }
            catch (Exception ex)
            {
                if (started && !process.HasExited) DataFetcher.StopTree(process, job);
                if (!IsDisposed) AppendLine(ex.Message);
            }
            finally
            {
                if (job != null) job.Dispose();
                job = null;
                process.Dispose();
                process = null;
            }
            if (IsDisposed || Disposing) return;
            progress.MarqueeAnimationSpeed = 0;
            progress.Style = ProgressBarStyle.Continuous;
            progress.Value = CompletedSuccessfully ? 100 : 0;
            status.Text = CompletedSuccessfully ? "补齐完成，关闭窗口后将刷新本地数据"
                : stopping != null ? "已取消" : "下载失败，请查看日志后重试";
            download.Visible = download.Enabled = !CompletedSuccessfully;
            download.Text = "重试";
            close.Enabled = true;
            close.Text = CompletedSuccessfully ? "完成" : "关闭";
            AcceptButton = CompletedSuccessfully ? close : download;
            RefreshSummary();
            if (closeAfterStop) Close();
        }

        private void CancelFetch()
        {
            if (stopping != null) return;
            close.Enabled = false;
            status.Text = "正在取消…";
            stopping = Task.Run(delegate { DataFetcher.StopTree(process, job); });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (process != null)
            {
                e.Cancel = true;
                closeAfterStop = true;
                CancelFetch();
            }
            base.OnFormClosing(e);
        }
    }
}
