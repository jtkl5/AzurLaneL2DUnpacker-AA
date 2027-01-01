using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace AzurLaneL2D
{
    // Only the clock runs on this thread. The form owns all input, model and GL calls.
    internal sealed class FramePacer : IDisposable
    {
        internal const int FrameMessage = 0x8000 + 120;
        private const uint HighResolution = 2;
        private const uint TimerAccess = 0x00100002; // SYNCHRONIZE | TIMER_MODIFY_STATE

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern SafeWaitHandle CreateWaitableTimerEx(IntPtr attributes, string name, uint flags, uint access);
        [DllImport("kernel32.dll")]
        private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long due, int period,
            IntPtr completion, IntPtr argument, bool resume);
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        private sealed class FrameTimer : WaitHandle
        {
            internal FrameTimer()
            {
                SafeWaitHandle = CreateWaitableTimerEx(IntPtr.Zero, null, HighResolution, TimerAccess);
            }
        }

        private readonly FrameTimer timer = new FrameTimer();
        private readonly AutoResetEvent changed = new AutoResetEvent(false);
        private readonly IntPtr window;
        private readonly Thread worker;
        private volatile int rate;
        private readonly ManualResetEvent ready = new ManualResetEvent(true);
        internal volatile bool Failed;

        internal FramePacer(IntPtr handle)
        {
            window = handle;
            Failed = timer.SafeWaitHandle.IsInvalid;
            if (Failed) return;
            worker = new Thread(Run) { IsBackground = true, Name = "Preview frame clock" };
            worker.Start();
        }

        internal void SetRate(int fps)
        {
            if (rate == fps) return;
            rate = fps;
            changed.Set();
        }

        internal void Acknowledge()
        {
            ready.Set();
        }

        private void Run()
        {
            var signals = new WaitHandle[] { changed, timer };
            var completion = new WaitHandle[] { changed, ready };
            while (true)
            {
                int fps = rate;
                if (fps < 0) return;
                if (fps == 0) { changed.WaitOne(); continue; }
                double period = (double)Stopwatch.Frequency / fps;
                double next = Stopwatch.GetTimestamp() + period;
                while (rate == fps)
                {
                    // Let the UI finish the last render before posting again. If it ran
                    // late, leave time for mouse, keyboard and paint messages.
                    if (WaitHandle.WaitAny(completion) == 0) break;
                    long now = Stopwatch.GetTimestamp();
                    if (next <= now) next = now + Stopwatch.Frequency / 1000.0;
                    double remaining = next - now;
                    long due = -Math.Max(1L, (long)(remaining * TimeSpan.TicksPerSecond / Stopwatch.Frequency));
                    if (!SetWaitableTimer(timer.SafeWaitHandle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
                    {
                        Failed = true;
                        PostMessage(window, FrameMessage, IntPtr.Zero, IntPtr.Zero);
                        return;
                    }
                    if (WaitHandle.WaitAny(signals) == 0) break;
                    ready.Reset();
                    if (!PostMessage(window, FrameMessage, IntPtr.Zero, IntPtr.Zero)) Acknowledge();
                    next += period;
                }
            }
        }

        public void Dispose()
        {
            SetRate(-1);
            if (worker != null) worker.Join();
            changed.Dispose();
            ready.Dispose();
            timer.Dispose();
        }
    }

    internal sealed partial class LivePreviewForm
    {
        private static readonly int[] FrameRates = { 60, 90, 120, 0 };
        private static readonly string RateFile = Path.Combine(AppPaths.BaseDir, "preview-fps.txt");
        private readonly PreviewButton rateButton = new PreviewButton("rate", "120 FPS", false);
        private readonly ContextMenuStrip rateMenu = new ContextMenuStrip();
        private FramePacer pacer;
        private int rateChoice = 120;
        private int frameRate = 120;
        private int displayCheckedAt;

        [StructLayout(LayoutKind.Explicit, Size = 220)]
        private struct DisplayMode
        {
            [FieldOffset(68)] internal ushort Size;
            [FieldOffset(184)] internal uint Frequency;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettings(string device, int mode, ref DisplayMode info);

        private int DisplayRate()
        {
            var mode = new DisplayMode { Size = (ushort)Marshal.SizeOf(typeof(DisplayMode)) };
            string screen = Screen.FromControl(ParentForm ?? this).DeviceName;
            if (EnumDisplaySettings(screen, -1, ref mode) && mode.Frequency >= 20 && mode.Frequency <= 1000)
                return (int)mode.Frequency;
            return 60;
        }

        private void SetupFrameRate()
        {
            try
            {
                int saved;
                if (File.Exists(RateFile) && int.TryParse(File.ReadAllText(RateFile), out saved) &&
                    Array.IndexOf(FrameRates, saved) >= 0) rateChoice = saved;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            rateButton.Font = UiTheme.F(9F, FontStyle.Bold);
            rateButton.AccessibleName = "切换预览帧率";
            rateMenu.Renderer = new LightMenuRenderer();
            PreviewTheme.SmoothFadeMenu(rateMenu);
            rateMenu.Font = UiTheme.F(9F, FontStyle.Regular);
            rateButton.Click += delegate {
                NoteUserInput();
                CloseMotionPicker();
                while (rateMenu.Items.Count > 0) rateMenu.Items[0].Dispose();
                AddRateChoices(rateMenu.Items);
                rateMenu.Show(rateButton, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
            };
            rateMenu.Closed += delegate { if (!Disposing && !IsDisposed) surface.Focus(); };
            RefreshFrameRate();
        }

        private void AddRateChoices(ToolStripItemCollection items)
        {
            foreach (int choice in FrameRates)
            {
                string text = choice == 0 ? "跟随显示器（" + DisplayRate() + " Hz）" : choice + " FPS";
                if (choice == 120) text += "（默认）";
                var item = new ToolStripMenuItem(text) { Checked = choice == rateChoice };
                item.Click += delegate { SelectFrameRate(choice); };
                items.Add(item);
            }
        }

        private void SelectFrameRate(int choice)
        {
            rateChoice = choice;
            RefreshFrameRate();
            SavePreference(RateFile, choice, "帧率");
        }

        private void SavePreference(string path, int choice, string label)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                try
                {
                    File.WriteAllText(temp, choice.ToString());
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            catch (Exception ex)
            {
                ShowNotice(label + "已切换，本次未能保存：" + ex.Message);
            }
        }

        private void RefreshFrameRate()
        {
            displayCheckedAt = Environment.TickCount;
            frameRate = rateChoice == 0 ? DisplayRate() : rateChoice;
            string label = rateChoice == 0 ? "跟随 " + frameRate + " Hz" : frameRate + " FPS";
            if (rateButton.Text != label || string.IsNullOrEmpty(tips.GetToolTip(rateButton)))
            {
                rateButton.Text = label;
                tips.SetToolTip(rateButton, "切换预览帧率 · " + label);
            }
            UpdatePacing();
        }

        private void UpdatePacing()
        {
            if (!IsHandleCreated || IsDisposed || Disposing) return;
            bool run = playing && !dragging;
            int rate = (ParentForm ?? this).WindowState == FormWindowState.Minimized ? 10 : frameRate;
            if (pacer == null && run) pacer = new FramePacer(Handle);
            if (pacer != null && !pacer.Failed)
            {
                pacer.SetRate(run ? rate : 0);
                return;
            }
            // Legacy systems without a high-resolution waitable timer.
            timer.Interval = Math.Max(1, 1000 / rate);
            timer.Enabled = run;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg != FramePacer.FrameMessage)
            {
                base.WndProc(ref m);
                return;
            }
            var source = pacer;
            if (source == null) return;
            try
            {
                if (source.Failed) { UpdatePacing(); return; }
                if (!playing || dragging || Disposing) return;
                if (rateChoice == 0 && unchecked(Environment.TickCount - displayCheckedAt) >= 1000)
                    RefreshFrameRate();
                Advance();
            }
            finally { if (pacer == source) source.Acknowledge(); }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (playing) UpdatePacing();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (pacer != null) { pacer.Dispose(); pacer = null; }
            base.OnHandleDestroyed(e);
        }
    }
}
