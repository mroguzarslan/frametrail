using System.Diagnostics;

namespace FrameTrail;

// Pausing closes a segment. Only active segments enter the final timeline.
sealed class Recorder
{
    readonly Func<bool, string, Stopwatch, AudioTrack>? audioFactory;
    public Recorder(Func<bool, string, Stopwatch, AudioTrack>? audioFactory = null) { this.audioFactory = audioFactory; }
    CaptureSegment? current;
    readonly List<string> segments = new();
    readonly Stopwatch elapsed = new();
    Rectangle bounds;
    bool mic, system;
    string working = "";
    Exception? failure;
    public string Output { get; private set; } = "";
    public bool IsPaused => current == null;
    public bool HasExited => current?.HasExited == true;
    public TimeSpan Elapsed => elapsed.Elapsed;

    public async Task Start(Rectangle bounds, bool mic, bool system, string output)
    {
        this.bounds = bounds; this.mic = mic; this.system = system; Output = output;
        working = Path.Combine(Path.GetDirectoryName(output)!, ".oturum-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(working);
        await Resume();
    }
    public void SetAudio(bool microphone, bool enabled)
    {
        current?.SetAudio(microphone, enabled);
        if (microphone) mic = enabled; else system = enabled;
    }
    public async Task Resume()
    {
        if (failure != null) throw new Exception("Önceki bölüm tamamlanamadı. Kayıtlar korunuyor: " + working, failure);
        if (current != null) return;
        var next = new CaptureSegment(audioFactory);
        elapsed.Start();
        try { await next.Start(bounds, mic, system, Path.Combine(working, $"part-{segments.Count:D4}.mp4")); current = next; }
        catch { elapsed.Stop(); throw; }
    }
    public async Task Pause()
    {
        if (current == null) return;
        elapsed.Stop();
        var closing = current; current = null;
        try { await closing.Stop(); segments.Add(closing.Output); }
        catch (Exception ex) { failure = ex; throw; }
    }
    public async Task Discard()
    {
        elapsed.Stop();
        var active = current;
        current = null;
        if (active != null) await active.Abort();
        if (Path.GetDirectoryName(working) != Path.GetDirectoryName(Output) ||
            !Path.GetFileName(working).StartsWith(".oturum-") ||
            !Guid.TryParseExact(Path.GetFileName(working).Substring(8), "N", out _))
            throw new InvalidOperationException("Oturum klasörü doğrulanamadı.");
        for (int attempt = 0; ; attempt++) { try { Directory.Delete(working, true); break; } catch (IOException) when (attempt < 10) { await Task.Delay(150); } }
    }
    public async Task Stop()
    {
        await Pause();
        if (failure != null) throw new Exception("Kayıt tamamlanamadı. Ham bölümler korunuyor: " + working, failure);
        if (segments.Count == 0) throw new Exception("Kaydedilmiş bölüm bulunamadı. Geçici klasör: " + working);
        if (segments.Count == 1) File.Move(segments[0], Output);
        else
        {
            var list = Path.Combine(working, "segments.txt");
            File.WriteAllLines(list, segments.Select(p => $"file '{Path.GetFileName(p)}'"));
            var result = Path.Combine(working, "complete.mp4");
            using var merge = CaptureSegment.Launch(new[] { "-hide_banner", "-y", "-f", "concat", "-safe", "1", "-i", list,
                "-map", "0:v:0", "-map", "0:a:0", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2", "-af", "aresample=async=1:first_pts=0", "-movflags", "+faststart", result });
            var log = merge.StandardError.ReadToEndAsync(); await merge.WaitForExitAsync();
            File.WriteAllText(Path.Combine(working, "merge.log"), await log);
            if (merge.ExitCode != 0) throw new Exception("Bölümler birleştirilemedi. Kayıtlar korunuyor: " + working);
            File.Move(result, Output);
        }
        for (int attempt = 0; ; attempt++) { try { Directory.Delete(working, true); break; } catch (IOException) when (attempt < 10) { await Task.Delay(150); } }
    }
}
