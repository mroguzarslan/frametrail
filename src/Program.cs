using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using NAudio.Wave.SampleProviders;

namespace FrameTrail;

static class Program
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string id);

    [STAThread]
    static void Main(string[] args)
    {
        SetCurrentProcessExplicitAppUserModelID("mroguzarslan.FrameTrail.Desktop");
        ApplicationConfiguration.Initialize();
        if (args.Contains("--render-ui"))
        {
            using var form = new MainForm(false);
            form.Show(); form.Hide(); form.Show(); Application.DoEvents(); form.Refresh();
            using var bitmap = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bitmap, form.ClientRectangle with { Width = form.Width, Height = form.Height });
            bitmap.Save(Path.Combine(AppContext.BaseDirectory, "ui-preview.png"));
            form.Close();
            using var countdown = new Countdown(new Rectangle(0, 0, 1000, 600));
            for (int n = 3; n > 0; n--)
            {
                countdown.Number(n);
                using var preview = new Bitmap(countdown.Width, countdown.Height);
                countdown.DrawToBitmap(preview, countdown.ClientRectangle);
                preview.Save(Path.Combine(AppContext.BaseDirectory, $"countdown-{n}.png"));
            }
            return;
        }
        if (args.Contains("--test"))
        {
            using var context = new ApplicationContext();
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            async void RunTest(object? sender, EventArgs e)
            {
                Application.Idle -= RunTest;
                try { await SmokeTest(); }
                catch (Exception ex) { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "test-error.txt"), ex.ToString()); Environment.ExitCode = 1; }
                finally { context.ExitThread(); }
            }
            Application.Idle += RunTest;
            Application.Run(context);
            return;
        }
        Application.Run(new MainForm());
    }
    static async Task SmokeTest()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "test-recordings");
        var folder = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(folder);
        var notes = new List<string>();
        var bounds = Screen.PrimaryScreen!.Bounds;
        await RecordingTests.VerifyMute(folder);
        var r = new Recorder(RecordingTests.CreateTrack);
        await r.Start(new Rectangle(bounds.X + 40, bounds.Y + 60, 640, 360), false, false, Path.Combine(folder, "pause-and-live-audio.mp4"));
        await Task.Delay(1000);
        r.SetAudio(true, true);
        await Task.Delay(1000);
        r.SetAudio(false, true); await Task.Delay(1000);
        r.SetAudio(true, false); await Task.Delay(1000);
        r.SetAudio(false, false); await Task.Delay(1000);
        await r.Pause(); var pausedAt = r.Elapsed;
        await Task.Delay(2500);
        if (r.Elapsed != pausedAt) throw new Exception("Paused clock advanced");
        r.SetAudio(false, true);
        await r.Resume(); await Task.Delay(1200);
        r.SetAudio(true, true); await Task.Delay(1000);
        await r.Pause(); await r.Stop();
        var silent = new Recorder(RecordingTests.CreateTrack);
        await silent.Start(new Rectangle(bounds.X, bounds.Y, 322, 242), false, false, Path.Combine(folder, "silent-resume.mp4"));
        await Task.Delay(800); await silent.Pause(); await Task.Delay(500); await silent.Resume(); await Task.Delay(800); await silent.Stop();
        notes.Add("PASS: synthetic microphone/system on/off, exact muted samples, pause clock, resume, stop while paused, silent segments. Active duration: " + r.Elapsed.TotalSeconds);
        notes.Add("Hardware audio initialization unavailable in this environment (E_HANDLE); synthetic audio used for engine tests.");
        notes.Add(await RecordingTests.VerifyFrames(folder));
        File.WriteAllLines(Path.Combine(root, "result.txt"), notes);
    }
}

sealed class RegionPicker : Form
{
    Point anchor; Rectangle rect; bool dragging;
    public Rectangle Selected { get; private set; }
    public RegionPicker(Rectangle bounds)
    {
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = bounds;
        Text = "Kayıt alanını seç"; BackColor = Color.Black; Opacity = .5; TransparencyKey = Color.Magenta; TopMost = true; DoubleBuffered = true; Cursor = Cursors.Cross; KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        MouseDown += (_, e) => { if (e.Button != MouseButtons.Left) return; anchor = e.Location; dragging = true; Capture = true; };
        MouseMove += (_, e) => { if (!dragging) return; rect = Rectangle.FromLTRB(Math.Min(anchor.X, e.X), Math.Min(anchor.Y, e.Y), Math.Max(anchor.X, e.X), Math.Max(anchor.Y, e.Y)); rect.Intersect(ClientRectangle); Invalidate(); };
        MouseUp += (_, _) => { if (!dragging) return; dragging = false; Capture = false; if (rect.Width < 16 || rect.Height < 16) return; Selected = new Rectangle(PointToScreen(rect.Location), rect.Size); DialogResult = DialogResult.OK; Close(); };
    }
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using var pen = new Pen(Color.Cyan, 3); if (rect.Width > 0 && rect.Height > 0) { e.Graphics.DrawRectangle(pen, Rectangle.Inflate(rect, 2, 2)); e.Graphics.FillRectangle(Brushes.Magenta, rect); } else e.Graphics.DrawString("Kaydedilecek alanı çiz • İptal: Esc", Font, Brushes.White, 25, 25); }
}


sealed class AudioTrack
{
    readonly IWaveIn capture;
    readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public string Path { get; }
    public double Offset { get; }
    public volatile bool Enabled = true;
    internal AudioTrack(IWaveIn testInput, string path, Stopwatch clock)
    { Path = path; Offset = clock.Elapsed.TotalSeconds; capture = StartCapture(testInput); }
    public AudioTrack(bool loopback, string path, Stopwatch clock)
    {
        Path = path;
        Offset = clock.Elapsed.TotalSeconds;
        try { capture = StartCapture(loopback ? new WasapiLoopbackCapture() : new WasapiCapture()); }
        catch (COMException) when (!loopback)
        {
            // Some microphone drivers reject shared WASAPI initialization.
            capture = StartCapture(new WaveInEvent { DeviceNumber = -1, WaveFormat = new WaveFormat(48000, 16, 1), BufferMilliseconds = 50 });
        }
    }
    IWaveIn StartCapture(IWaveIn input)
    {
        WaveFileWriter? writer = null;
        try
        {
            writer = new WaveFileWriter(Path, input.WaveFormat);
            input.DataAvailable += (_, e) => { if (!Enabled) Array.Clear(e.Buffer, 0, e.BytesRecorded); writer.Write(e.Buffer, 0, e.BytesRecorded); };
            input.RecordingStopped += (_, e) => { writer.Dispose(); if (e.Exception != null) stopped.TrySetException(e.Exception); else stopped.TrySetResult(); };
            input.StartRecording(); return input;
        }
        catch { writer?.Dispose(); input.Dispose(); throw; }
    }
    Task? stopTask;
    public Task Stop() => stopTask ??= StopCore();
    async Task StopCore() { try { capture.StopRecording(); await stopped.Task.WaitAsync(TimeSpan.FromSeconds(10)); } finally { capture.Dispose(); } }
}

sealed class CaptureSegment
{
    readonly Func<bool, string, Stopwatch, AudioTrack>? audioFactory;
    public CaptureSegment(Func<bool, string, Stopwatch, AudioTrack>? audioFactory = null) { this.audioFactory = audioFactory; }
    Process? video;
    Task<string>? videoLog;
    readonly List<AudioTrack> tracks = new();
    AudioTrack? microphone, speaker;
    readonly Stopwatch clock = new();
    WasapiOut? silence;
    string temp = "";
    public string Output { get; private set; } = "";
    public bool HasExited => video?.HasExited == true;
    static string FFmpeg => File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe")) ? System.IO.Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe") : "ffmpeg.exe";
    public static Process Launch(IEnumerable<string> args)
    {
        var info = new ProcessStartInfo(FFmpeg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return Process.Start(info) ?? throw new InvalidOperationException("Kayıt motoru başlatılamadı.");
    }
    public async Task Start(Rectangle b, bool mic, bool system, string output)
    {
        Output = output; temp = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(output)!, ".kayit-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temp);
        try
        {
            clock.Restart();
            video = Launch(new[] { "-hide_banner", "-y", "-f", "gdigrab", "-framerate", "30", "-offset_x", b.X.ToString(), "-offset_y", b.Y.ToString(), "-video_size", $"{b.Width}x{b.Height}", "-draw_mouse", "1", "-i", "desktop", "-vf", "pad=ceil(iw/2)*2:ceil(ih/2)*2", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "23", "-pix_fmt", "yuv420p", System.IO.Path.Combine(temp, "video.mkv") });
            videoLog = video.StandardError.ReadToEndAsync();
            SetAudio(false, system);
            SetAudio(true, mic);
            await Task.Delay(700);
            if (video.HasExited) throw new Exception("Ekran kaydı başlatılamadı: " + await videoLog);
        }
        catch
        {
            foreach (var track in tracks) { try { await track.Stop(); } catch { } } tracks.Clear();
            silence?.Dispose(); silence = null;
            if (video != null) { if (!video.HasExited) video.Kill(true); await video.WaitForExitAsync(); video.Dispose(); video = null; }
            throw;
        }
    }
    public async Task Abort()
    {
        try
        {
            if (video != null && !video.HasExited) { try { await video.StandardInput.WriteLineAsync("q"); await video.StandardInput.FlushAsync(); await video.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); } catch { if (!video.HasExited) video.Kill(); await video.WaitForExitAsync(); } }
        }
        finally
        {
            video?.Dispose(); video = null;
            try { await Task.WhenAll(tracks.Select(t => t.Stop())); }
            finally { silence?.Dispose(); }
        }
    }
    public void SetAudio(bool isMic, bool enabled)
    {
        var track = isMic ? microphone : speaker;
        if (track == null && enabled)
        {
            if (!isMic && silence == null && audioFactory == null)
            {
                var output = new WasapiOut();
                try { output.Init(new SignalGenerator(48000, 2) { Gain = 0 }.ToWaveProvider()); output.Play(); silence = output; }
                catch { output.Dispose(); throw; }
            }
            var path = System.IO.Path.Combine(temp, isMic ? "mic.wav" : "system.wav");
            track = audioFactory == null ? new AudioTrack(!isMic, path, clock) : audioFactory(isMic, path, clock);
            tracks.Add(track);
            if (isMic) microphone = track; else speaker = track;
        }
        if (track != null) track.Enabled = enabled;
    }
    public async Task Stop()
    {
        try
        {
            if (video == null) throw new InvalidOperationException("Aktif kayıt yok.");
            bool premature = video.HasExited;
            if (!premature) { await video.StandardInput.WriteLineAsync("q"); await video.StandardInput.FlushAsync(); }
            await Task.WhenAll(tracks.Select(t => t.Stop()));
            silence?.Dispose(); silence = null;
            await video.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            var log = await videoLog!; File.WriteAllText(System.IO.Path.Combine(temp, "capture.log"), log);
            if (premature || video.ExitCode != 0) throw new Exception("Görüntü kaydı beklenmedik şekilde durdu.");
            var args = new List<string> { "-hide_banner", "-y", "-i", System.IO.Path.Combine(temp, "video.mkv") };
            foreach (var t in tracks) args.AddRange(new[] { "-itsoffset", t.Offset.ToString("F3", System.Globalization.CultureInfo.InvariantCulture), "-i", t.Path });
            if (tracks.Count == 0) args.AddRange(new[] { "-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo" });
            args.AddRange(new[] { "-map", "0:v:0", "-c:v", "copy", "-video_track_timescale", "15360" });
            if (tracks.Count > 0)
            {
                var filter = tracks.Count == 2 ? "[1:a]aresample=async=1:first_pts=0[a1];[2:a]aresample=async=1:first_pts=0[a2];[a1][a2]amix=inputs=2:duration=longest:normalize=0,alimiter=limit=0.95,apad[a]" : "[1:a]aresample=async=1:first_pts=0,apad[a]";
                args.AddRange(new[] { "-filter_complex", filter, "-map", "[a]", "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2", "-shortest" });
            }
            else args.AddRange(new[] { "-map", "1:a:0", "-c:a", "aac", "-ar", "48000", "-ac", "2", "-b:a", "192k", "-shortest" });
            var staged = System.IO.Path.Combine(temp, "final.mp4");
            args.AddRange(new[] { "-movflags", "+faststart", staged });
            using var mux = Launch(args); var muxLog = mux.StandardError.ReadToEndAsync(); await mux.WaitForExitAsync();
            File.WriteAllText(System.IO.Path.Combine(temp, "export.log"), await muxLog);
            if (mux.ExitCode != 0) throw new Exception("MP4 dosyası hazırlanamadı.");
            File.Move(staged, Output); Directory.Delete(temp, true);
        }
        catch (Exception ex) { throw new Exception($"{ex.Message}\nGeçici kayıtlar korunuyor:\n{temp}", ex); }
        finally
        {
            try { await Task.WhenAll(tracks.Select(t => t.Stop())); } catch { }
            silence?.Dispose();
            if (video != null) { if (!video.HasExited) video.Kill(true); video.Dispose(); video = null; }
        }
    }
}
