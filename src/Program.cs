using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("1.0.0")]
[assembly: AssemblyDescription("Azur Lane skin unpacker")]
[assembly: AssemblyProduct("1.0.0")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace AzurLaneL2D
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            CubismRuntime.EnsureExtracted();
            if (args != null && args.Length >= 3 && args[0] == "--self-test")
            {
                return RunSelfTest(args[1], args[2], Array.IndexOf(args, "--faces") >= 0, Array.IndexOf(args, "--live2d") >= 0);
            }
            if (args != null && args.Length >= 4 && args[0] == "--selection-test")
            {
                return RunSelectionTest(args[1], args[2], args[3]);
            }
            if (args != null && args.Length >= 3 && args[0] == "--viewer-test")
            {
                // Accept the old command line with a redundant directory argument.
                int modelIndex = args.Length >= 4 ? 2 : 1;
                return RunViewerTest(args[modelIndex], args[modelIndex + 1]);
            }
            if (args != null && args.Length >= 2 && args[0] == "--viewer-detect")
            {
                try
                {
                    string found = Directory.Exists(AppPaths.PreviewRuntimeDir) ? AppPaths.PreviewRuntimeDir : "";
                    File.WriteAllText(args[1], found ?? "", Encoding.UTF8);
                    return string.IsNullOrEmpty(found) ? 1 : 0;
                }
                catch (Exception ex)
                {
                    try { File.WriteAllText(args[1], "ERROR: " + ex.Message, Encoding.UTF8); } catch { }
                    return 1;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                WriteErrorLog("Unhandled thread exception", e.Exception);
                try
                {
                    MessageBox.Show("程序出现未处理的异常：\n\n" + e.Exception.Message + "\n\n" + e.Exception.GetType().FullName,
                        "碧蓝立绘工坊", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch { }
            };
            try
            {
                if (args != null && args.Length >= 2 && args[0] == "--preview")
                {
                    bool immersive = Array.IndexOf(args, "--immersive", 2) >= 0;
                    string alternate=args.Length>=4 && args[2]=="--alternate" ? args[3] : null;
                    string partner=alternate==null ? SkinTags.PartnerPath(args[1],AppConfig.Load().GalleryData) : null;
                    using (Form preview = alternate!=null || partner!=null
                        ? (Form)new PlusPreviewForm(args[1], alternate) { StartImmersive = immersive, PartnerPath=partner }
                        : new LivePreviewForm(args[1]) { StartImmersive = immersive })
                        Application.Run(preview);
                    return 0;
                }
                AppConfig cfg = AppConfig.Load();
                Application.Run(new MainForm(cfg));
                return 0;
            }
            catch (Exception ex)
            {
                WriteErrorLog("Startup failure", ex);
                try
                {
                    MessageBox.Show("程序启动失败：\n\n" + ex.Message + "\n\n" + ex.GetType().FullName +
                        "\n\n详细信息已写入：\n" + ErrorLogPath,
                        "碧蓝立绘工坊", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch { }
                return 1;
            }
        }

        private static string ErrorLogPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "error.log"); }
        }

        private static void WriteErrorLog(string context, Exception ex)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + context);
                if (ex != null) sb.AppendLine(ex.ToString());
                sb.AppendLine("------------------------------------------------------------");
                File.AppendAllText(ErrorLogPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private static int RunSelectionTest(string sourceDir, string outputDir, string resultFile)
        {
            StringBuilder logBuf = new StringBuilder();
            object logLock = new object();
            Action<string> log = delegate(string line)
            {
                lock (logLock) logBuf.AppendLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line);
            };
            try
            {
                string sourceRoot = Path.GetFullPath(sourceDir);
                string outputPath = Path.GetFullPath(outputDir);
                NameMapping names = NameMapping.Load(AppPaths.NamesJsonPath);
                SkinSource source = new SkinSource();
                source.Root = sourceRoot;
                List<SkinChoice> choices = source.Read(names, CancellationToken.None);
                SkinChoice selected = null;
                foreach (SkinChoice choice in choices)
                {
                    if (choice.Type != null && choice.Type.StartsWith("Live2D", StringComparison.OrdinalIgnoreCase))
                    {
                        selected = choice;
                        break;
                    }
                }
                if (selected == null)
                {
                    File.WriteAllText(resultFile, "FAIL\r\nNo Live2D choice under " + sourceRoot, new UTF8Encoding(false));
                    return 1;
                }
                SkinRequest request = new SkinRequest();
                request.Source = source;
                request.Files = new List<BundleFile>(selected.Files);
                request.Faces = false;
                ExtractOptions opt = new ExtractOptions();
                opt.Selection = request;
                opt.Output = outputPath;
                opt.CliPath = AppPaths.ResolveCli(AppConfig.Load().CliPath);
                opt.Scope = ExtractScopes.Live2D;
                opt.GroupOption = "modelName";
                Extractor extractor = new Extractor();
                ExtractionResult result = extractor.Run(opt, log, null);
                int models = result.Success ? ModelScanner.Scan(outputPath, names).Count : 0;
                string summary = (result.Success && models > 0 ? "OK" : "FAIL") +
                    "\r\nSuccess=" + result.Success + "\r\nExitCode=" + result.ExitCode +
                    "\r\nCancelled=" + result.Cancelled + "\r\nError=" + (result.Error ?? "") +
                    "\r\nModels=" + models + "\r\nChoice=" + selected.Key + "\r\nFiles=" + selected.Files.Count +
                    "\r\n" + logBuf.ToString();
                File.WriteAllText(resultFile, summary, new UTF8Encoding(false));
                return result.Success && models > 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(resultFile, "FAIL\r\nEXCEPTION: " + ex + "\r\n" + logBuf.ToString(), new UTF8Encoding(false)); }
                catch { }
                return 1;
            }
        }

        private static int RunViewerTest(string modelJson, string resultFile)
        {
            try
            {
                using (var preview = new LivePreviewForm(modelJson))
                {
                    preview.LoadModel();
                    File.WriteAllText(resultFile, "OK\r\n" + preview.Text + "\r\nMultisampleSamples=" + preview.MultisampleSamples, Encoding.UTF8);
                }
                return 0;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(resultFile, "FAIL\r\n" + ex, Encoding.UTF8); } catch { }
                return 1;
            }
        }

        private static int RunSelfTest(string input, string output, bool faces, bool liveOnly)
        {
            StringBuilder logBuf = new StringBuilder();
            object logLock = new object();
            Action<string> log = delegate(string line)
            {
                lock (logLock)
                {
                    logBuf.AppendLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line);
                }
            };
            Summary summary = new Summary();
            try
            {
                string inputPath = Path.GetFullPath(input);
                string outputPath = Path.GetFullPath(output);
                Directory.CreateDirectory(outputPath);
                AppConfig cfg = AppConfig.Load();
                string cli = AppPaths.ResolveCli(cfg.CliPath);
                NameMapping names = NameMapping.Load(AppPaths.NamesJsonPath);
                log("input=" + inputPath);
                log("output=" + outputPath);
                log("cli=" + cli);
                log("cli exists=" + File.Exists(cli));
                log("names count=" + names.Count);
                summary.Input = inputPath;
                summary.Output = outputPath;
                summary.CliPath = cli;
                summary.NameMappingCount = names.Count;

                ExtractOptions opt = new ExtractOptions();
                opt.Input = inputPath;
                opt.Output = outputPath;
                opt.CliPath = cli;
                opt.Scope = liveOnly ? ExtractScopes.Live2D : ExtractScopes.AllSkins;
                opt.ExtractFaces = faces && !liveOnly;
                opt.GroupOption = "modelName";
                opt.SearchByFilename = false;
                opt.Overwrite = false;
                opt.ForceBezier = false;
                opt.AnimationClip = false;

                Extractor extractor = new Extractor();
                ExtractionResult result = extractor.Run(opt, log, null);
                summary.ExitCode = result.ExitCode;
                summary.Cancelled = result.Cancelled;
                summary.Error = result.Error;
                summary.Success = result.Success;
                summary.Warnings = result.Warnings;
                log("run success=" + result.Success + ", exitCode=" + result.ExitCode + ", cancelled=" + result.Cancelled + ", error=" + (result.Error ?? ""));
                if (result.Error != null) log("ERROR: " + result.Error);

                List<ModelInfo> models = liveOnly ? ModelScanner.Scan(outputPath, names) : SkinScanner.Scan(outputPath, names);
                log(SkinScanner.Describe(models));
                summary.ModelCount = models.Count;
                summary.Models = models;
                foreach (ModelInfo m in models)
                {
                    log(m.Kind + "=" + m.AssetName + " | display=" + (m.DisplayName ?? "") + " | approx=" + m.DisplayApproximate +
                        " | motions=" + m.MotionGroupCount + "/" + m.MotionCount + " | textures=" + m.TextureCount +
                        " | moc=" + m.MocFileName + " | bytes=" + m.TotalBytes + " | json=" + m.JsonPath);
                }
                log("model count=" + models.Count);
            }
            catch (Exception ex)
            {
                summary.Success = false;
                summary.Error = ex.Message;
                log("SELF-TEST EXCEPTION: " + ex);
            }
            try
            {
                string outputPath = Path.GetFullPath(output);
                Directory.CreateDirectory(outputPath);
                File.WriteAllText(Path.Combine(outputPath, "self-test.log"), logBuf.ToString(), new UTF8Encoding(false));
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;
                summary.Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                File.WriteAllText(Path.Combine(outputPath, "self-test.json"), ser.Serialize(summary), new UTF8Encoding(false));
            }
            catch { }
            return summary.Success && summary.ModelCount > 0 ? 0 : 1;
        }

        private sealed class Summary
        {
            public string Timestamp { get; set; }
            public string Input { get; set; }
            public string Output { get; set; }
            public string CliPath { get; set; }
            public int NameMappingCount { get; set; }
            public bool Success { get; set; }
            public int ExitCode { get; set; }
            public bool Cancelled { get; set; }
            public string Error { get; set; }
            public List<string> Warnings { get; set; }
            public int ModelCount { get; set; }
            public List<ModelInfo> Models { get; set; }
        }
    }
}
