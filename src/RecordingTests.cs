using System.Diagnostics;
using NAudio.Wave;

namespace FrameTrail;

static class RecordingTests
{
    internal static AudioTrack CreateTrack(bool mic, string path, Stopwatch clock) => new(new TestInput(mic ? 440 : 880, true), path, clock);
    internal static async Task VerifyMute(string folder)
    {
        var input = new TestInput(440, false);
        var path = Path.Combine(folder, "mute-samples.wav");
        var track = new AudioTrack(input, path, Stopwatch.StartNew());
        input.Emit(); track.Enabled = false; input.Emit(); track.Enabled = true; input.Emit();
        await track.Stop();
        using var reader = new WaveFileReader(path);
        var bytes = new byte[5760]; var count = reader.Read(bytes, 0, bytes.Length);
        if (count != bytes.Length || bytes.Take(1920).All(x => x == 0) || bytes.Skip(1920).Take(1920).Any(x => x != 0) || bytes.Skip(3840).All(x => x == 0))
            throw new Exception("Mute/re-enable PCM sample test failed");
    }
    internal static async Task<string> VerifyFrames(string folder)
    {
        int index = 0;
        foreach (var screen in Screen.AllScreens)
        {
            var area = new Rectangle(screen.Bounds.X + 80, screen.Bounds.Y + 100, 640, 240);
            using var background = new Form { StartPosition = FormStartPosition.Manual, Bounds = area, FormBorderStyle = FormBorderStyle.None,
                AutoScaleMode = AutoScaleMode.None, TopMost = true, BackColor = Color.FromArgb(20, 40, 60), ShowInTaskbar = false };
            background.Show(); background.Hide(); background.Show(); Application.DoEvents(); background.Refresh();
            // Verify the test surface is on the desktop visible to the capture engine.
            var baseline = Path.Combine(folder, $"baseline-{index}.png");
            using (var baselineGrab = CaptureSegment.Launch(new[] { "-hide_banner", "-y", "-f", "gdigrab", "-framerate", "1", "-offset_x", area.X.ToString(), "-offset_y", area.Y.ToString(), "-video_size", "640x240", "-draw_mouse", "0", "-i", "desktop", "-frames:v", "1", baseline }))
            { var baselineLog = baselineGrab.StandardError.ReadToEndAsync(); await baselineGrab.WaitForExitAsync(); if (baselineGrab.ExitCode != 0) throw new Exception(await baselineLog); }
            using (var baselineImage = new Bitmap(baseline))
            {
                var c = baselineImage.GetPixel(320, 120);
                if (c.R != 20 || c.G != 40 || c.B != 60) return "NOT VERIFIED: overlay capture exclusion; test windows are not visible on the captured desktop in this execution environment.";
            }
            using var frame = new RecordingFrame(area, Theme.Red); frame.Show();
            if (!frame.Bounds.Contains(area) || frame.Region!.IsVisible(frame.RectangleToClient(area))) throw new Exception("Frame bounds do not match selected screen");
            using var main = new MainForm(false) { StartPosition = FormStartPosition.Manual, Location = new Point(area.X + 10, area.Y + 60) };
            main.Show(); main.ExcludeFromCapture();
            await Task.Delay(500);
            var file = Path.Combine(folder, $"frame-screen-{++index}.png");
            using var grab = CaptureSegment.Launch(new[] { "-hide_banner", "-y", "-f", "gdigrab", "-framerate", "1", "-offset_x", area.X.ToString(), "-offset_y", area.Y.ToString(), "-video_size", "640x240", "-draw_mouse", "0", "-i", "desktop", "-frames:v", "1", file });
            var log = grab.StandardError.ReadToEndAsync(); await grab.WaitForExitAsync();
            if (grab.ExitCode != 0) throw new Exception(await log);
            using var image = new Bitmap(file);
            foreach (var point in new[] { new Point(1, 1), new Point(320, 100), new Point(638, 238) })
            {
                var c = image.GetPixel(point.X, point.Y);
                if (Math.Abs(c.R - 20) > 3 || Math.Abs(c.G - 40) > 3 || Math.Abs(c.B - 60) > 3)
                    throw new Exception($"Capture exclusion failed on screen {index}, point {point}: {c}");
            }
        }
        return $"PASS: selected bounds and capture exclusion on {index} screens";
    }
    sealed class TestInput : IWaveIn
    {
        readonly int frequency; readonly bool timed; readonly object gate = new();
        System.Threading.Timer? timer; long sample; bool stopped;
        public TestInput(int frequency, bool timed) { this.frequency = frequency; this.timed = timed; }
        public WaveFormat WaveFormat { get; set; } = new(48000, 16, 1);
        public event EventHandler<WaveInEventArgs>? DataAvailable;
        public event EventHandler<StoppedEventArgs>? RecordingStopped;
        public void StartRecording() { if (timed) timer = new System.Threading.Timer(_ => Emit(), null, 0, 20); }
        public void Emit()
        {
            lock (gate)
            {
                if (stopped) return;
                var bytes = new byte[1920];
                for (int i = 0; i < 960; i++) { short s = (short)(8000 * Math.Sin(2 * Math.PI * frequency * sample++ / 48000)); bytes[i * 2] = (byte)s; bytes[i * 2 + 1] = (byte)(s >> 8); }
                DataAvailable?.Invoke(this, new WaveInEventArgs(bytes, bytes.Length));
            }
        }
        public void StopRecording() { timer?.Dispose(); timer = null; lock(gate) { stopped = true; RecordingStopped?.Invoke(this, new StoppedEventArgs()); } }
        public void Dispose() { timer?.Dispose(); }
    }
}
