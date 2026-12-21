using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FrameTrail;

static class Theme
{
    public static readonly Color Background = Color.FromArgb(16, 20, 30), Card = Color.FromArgb(25, 31, 44),
        Text = Color.FromArgb(235, 240, 250), Muted = Color.FromArgb(151, 165, 187), Accent = Color.FromArgb(98, 218, 203),
        Red = Color.FromArgb(251, 96, 119), Amber = Color.FromArgb(255, 195, 90);
    public static Button Button(string text, int width = 150, bool primary = false) => new FlatButton()
    {
        Text = text, Width = width, Height = 42, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
        BackColor = primary ? Accent : Card, ForeColor = primary ? Background : Text,
        Font = new Font("Segoe UI", 10, FontStyle.Bold), Margin = new Padding(0, 0, 10, 0),
        FlatAppearance = { BorderSize = 0 }
    };
    public static CheckBox Toggle(string text) => new()
    {
        Text = text, Appearance = Appearance.Button, AutoSize = false, Width = 246, Height = 48,
        TextAlign = ContentAlignment.MiddleCenter, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
        FlatAppearance = { BorderSize = 1, BorderColor = Color.FromArgb(58, 70, 90), CheckedBackColor = Color.FromArgb(32, 83, 81) },
        BackColor = Card, ForeColor = Text, Margin = new Padding(0, 0, 12, 0)
    };
    public static Label Label(string text, int size = 10, Color? color = null) => new()
    { Text = text, AutoSize = true, ForeColor = color ?? Text, Font = new Font("Segoe UI", size), Margin = new Padding(0, 0, 0, 10) };
    static readonly Stream iconData = typeof(Theme).Assembly.GetManifestResourceStream("Recorder.ico")!;
    public static Icon Icon { get; } = new Icon(iconData, 32, 32);
    public static Icon SmallIcon { get; } = new Icon(Icon, 16, 16);
}

sealed class FlatButton : Button
{
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), ForeColor, BackColor);
    }
}

sealed class MainForm : Form
{
    readonly ComboBox monitors = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 520, FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Text };
    readonly CheckBox mic = Theme.Toggle("Mikrofon · Kapalı"), system = Theme.Toggle("Bilgisayar sesi · Kapalı");
    readonly Button region = Theme.Button("Alan seç", 165), full = Theme.Button("Tam ekran", 165),
        start = Theme.Button("●  Kaydı başlat", 180, true), pause = Theme.Button("Ⅱ  Duraklat", 155), stop = Theme.Button("■  Bitir ve kaydet", 165),
        folderButton = Theme.Button("Klasörü değiştir", 165), open = Theme.Button("Kayıtları aç", 165);
    readonly Label selection = Theme.Label(""), status = Theme.Label("Hazır", 12), destination = Theme.Label("", 9, Theme.Muted),
        time = Theme.Label("00:00:00", 32);
    readonly CheckBox showFrame = new() { Text = "Kayıt alanının çerçevesini göster", Checked = true, AutoSize = true, ForeColor = Theme.Muted };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    readonly NotifyIcon tray;
    RecordingFrame? frame;
    readonly Button discard = Theme.Button("Bitir ve iptal et", 165);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Ekran Kayıtları");
    Rectangle? area;
    Recorder? recorder;
    bool busy, syncing, shortcutAttempted;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr kind, IntPtr icon);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Supply both sizes again whenever Windows recreates the window.
        SendMessage(Handle, 0x80, 1, Theme.Icon.Handle);
        SendMessage(Handle, 0x80, 0, Theme.SmallIcon.Handle);
    }

    public MainForm(bool shortcuts = true)
    {
        Text = "FrameTrail"; Icon = Theme.Icon; BackColor = Theme.Background; ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 10); ClientSize = new Size(590, 820); MinimumSize = new Size(606, 759);
        StartPosition = FormStartPosition.CenterScreen;
        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(32, 24, 24, 24) };
        Controls.Add(layout);
        var heading = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 5) };
        heading.Controls.Add(new PictureBox { Image = Icon.ToBitmap(), Size = new Size(44, 44), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 0, 12, 0) });
        heading.Controls.Add(Theme.Label("FrameTrail", 25)); layout.Controls.Add(heading);
        layout.Controls.Add(Theme.Label("Anlat. Göster. Kaydet.", 11, Theme.Muted));
        AddSection(layout, "01  KAYIT ALANI"); layout.Controls.Add(monitors);
        foreach (var s in Screen.AllScreens) monitors.Items.Add($"Ekran {monitors.Items.Count + 1}   ·   {s.Bounds.Width} × {s.Bounds.Height}{(s.Primary ? "   ·   Ana ekran" : "")}");
        monitors.SelectedIndex = Math.Max(0, Array.FindIndex(Screen.AllScreens, s => s.Primary));
        monitors.DrawMode = DrawMode.OwnerDrawFixed; monitors.ItemHeight = 26;
        monitors.DrawItem += (_, e) => {
            if (e.Graphics == null) return;
            using var bg = new SolidBrush(Theme.Card); e.Graphics.FillRectangle(bg, e.Bounds);
            if (e.Index >= 0) TextRenderer.DrawText(e.Graphics, monitors.Items[e.Index]?.ToString() ?? "", Font, e.Bounds, Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            e.DrawFocusRectangle();
        };
        layout.Controls.Add(Row(full, region)); layout.Controls.Add(selection); layout.Controls.Add(showFrame);
        AddSection(layout, "02  SES KAYNAKLARI"); layout.Controls.Add(Row(mic, system));
        layout.Controls.Add(Theme.Label("Kayıt sırasında da bağımsız açıp kapatabilirsin.", 9, Theme.Muted));
        AddSection(layout, "03  KAYIT"); layout.Controls.Add(time); layout.Controls.Add(status);
        start.Width = pause.Width = stop.Width = discard.Width = 250;
        var actions = Row(start, pause);
        actions.Margin = new Padding(0, 6, 0, 0);
        layout.Controls.Add(actions);
        layout.Controls.Add(Row(stop, discard));
        discard.Click += async (_, _) => await End(true);
        layout.Controls.Add(Theme.Label("Ctrl + Shift + F9   Duraklat / devam et", 9, Theme.Muted));
        layout.Controls.Add(Theme.Label("Ctrl + Shift + F10   Bitir ve kaydet", 9, Theme.Muted));
        layout.Controls.Add(Row(folderButton, open)); destination.MaximumSize = new Size(520, 0); destination.Text = folder; layout.Controls.Add(destination);
        discard.ForeColor = Theme.Red;
        mic.CheckedChanged += (_, _) => AudioChanged(true, mic.Checked);
        system.CheckedChanged += (_, _) => AudioChanged(false, system.Checked);
        full.Click += (_, _) => { area = null; UpdateArea(); };
        monitors.SelectedIndexChanged += (_, _) => { area = null; UpdateArea(); };
        region.Click += (_, _) => {
            frame?.Hide(); Hide(); using var picker = new RegionPicker(SelectedScreen.Bounds);
            if (picker.ShowDialog() == DialogResult.OK) area = picker.Selected;
            Show(); Activate(); UpdateArea();
        };
        showFrame.CheckedChanged += (_, _) => UpdateFrame();
        folderButton.Click += (_, _) => { using var d = new FolderBrowserDialog { InitialDirectory = folder }; if (d.ShowDialog() == DialogResult.OK) { folder = d.SelectedPath; destination.Text = folder; } };
        open.Click += (_, _) => { try { Directory.CreateDirectory(folder); Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); } catch(Exception ex) { ShowError(ex); } };
        start.Click += async (_, _) => await Begin(); pause.Click += async (_, _) => await PauseResume(); stop.Click += async (_, _) => await End();
        timer.Tick += async (_, _) => { RefreshStatus(); if (recorder?.HasExited == true && !busy) await End(); };
        tray = new NotifyIcon { Icon = Icon, Text = "FrameTrail", Visible = true };
        var menu = new ContextMenuStrip(); menu.Items.Add("Kontrolleri göster", null, (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); });
        menu.Items.Add("Duraklat / devam et", null, async (_, _) => await PauseResume());
        menu.Items.Add("Bitir ve iptal et", null, async (_, _) => await End(true));
        menu.Items.Add("Bitir ve kaydet", null, async (_, _) => await End()); tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); };
        FormClosing += async (_, e) => { if (busy) { e.Cancel = true; return; } if (recorder != null) { e.Cancel = true;
            var choice = MessageBox.Show(this, "Kayıt kaydedilsin mi? Hayır seçeneği bu kaydı siler.", "Kaydı bitir", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (choice != DialogResult.Cancel && !busy) { await End(choice == DialogResult.No, true); if (recorder == null) Close(); } } };
        FormClosed += (_, _) => { timer.Dispose(); tray.Dispose(); frame?.Dispose();  UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2); };
        Shown += (_, _) => {
            if (!shortcuts || shortcutAttempted) return;
            shortcutAttempted = true;
            var stopOk = RegisterHotKey(Handle, 1, 0x4006, (uint)Keys.F10); var pauseOk = RegisterHotKey(Handle, 2, 0x4006, (uint)Keys.F9);
            if (!stopOk || !pauseOk) status.Text = "Bazı kısayollar meşgul; düğmeleri kullanabilirsin.";
        };
        UpdateArea(); SetControls();
    }
    Screen SelectedScreen => Screen.AllScreens[Math.Clamp(monitors.SelectedIndex, 0, Screen.AllScreens.Length - 1)];
    Rectangle BoundsToRecord => area ?? SelectedScreen.Bounds;
    static void AddSection(FlowLayoutPanel p, string text) { var l = Theme.Label(text, 9, Theme.Accent); l.Margin = new Padding(0, 10, 0, 6); p.Controls.Add(l); }
    static FlowLayoutPanel Row(params Control[] controls) { var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 10, 0, 10) }; p.Controls.AddRange(controls); return p; }
    void UpdateArea() { var b = BoundsToRecord; selection.Text = $"{(area.HasValue ? "Seçili alan" : "Tam ekran")}   /   {b.Width} × {b.Height} px"; UpdateFrame(); }
    void UpdateFrame()
    {
        frame?.Dispose(); frame = null;
        if (!showFrame.Checked || (!area.HasValue && recorder == null && !busy)) return;
        if (BoundsToRecord == SelectedScreen.Bounds) return;
        frame = new RecordingFrame(BoundsToRecord, recorder == null ? Theme.Accent : recorder.IsPaused ? Theme.Amber : Theme.Red); frame.Show();
    }
    void SetControls()
    {
        var idle = recorder == null && !busy;
        foreach (var c in new Control[] { monitors, region, full, folderButton, start }) c.Enabled = idle;


        pause.Enabled = discard.Enabled = stop.Enabled = recorder != null && !busy;
        mic.Enabled = system.Enabled = !busy;
    }
    void AudioChanged(bool isMic, bool enabled)
    {
        if (syncing) return;
        try { recorder?.SetAudio(isMic, enabled); }
        catch (Exception ex) { syncing = true; (isMic ? mic : system).Checked = !enabled; syncing = false; ShowError(new Exception((isMic ? "Mikrofon" : "Bilgisayar sesi") + " açılamadı. Cihazın bağlı ve kullanılabilir olduğundan emin ol. Görüntü kaydı devam ediyor.\n\n" + ex.Message)); }
        mic.Text = "Mikrofon · " + (mic.Checked ? "Açık" : "Kapalı");
        system.Text = "Bilgisayar sesi · " + (system.Checked ? "Açık" : "Kapalı"); SetControls();
    }
    void RefreshStatus()
    {
        if (recorder == null) return;
        time.Text = recorder.Elapsed.ToString(@"hh\:mm\:ss");
        if (!busy) { status.Text = recorder.IsPaused ? "Ⅱ  Duraklatıldı · Bekleme süresi kayda eklenmez" : "●  Kaydediliyor"; status.ForeColor = recorder.IsPaused ? Theme.Amber : Theme.Red; }
        pause.Text = recorder.IsPaused ? "▶  Devam et" : "Ⅱ  Duraklat";
    }
    internal bool ExcludeFromCapture() => SetWindowDisplayAffinity(Handle, 0x11);
    async Task Begin()
    {
        if (busy || recorder != null) return; busy = true; SetControls(); UpdateFrame();
        try
        {
            Directory.CreateDirectory(folder);
            var output = Path.Combine(folder, $"Kayit-{DateTime.Now:yyyy-MM-dd-HH-mm-ss}-{Guid.NewGuid().ToString("N")[..4]}.mp4");
            var target = BoundsToRecord;
            time.Text = "00:00:00";
            using (var overlay = new Countdown(target))
            {
                overlay.Show();
                for (int i = 3; i > 0; i--)
                {
                    overlay.Number(i);
                    status.Text = $"{i} saniye sonra başlıyor…";
                    await Task.Delay(1000);
                }
            }
            if (Bounds.IntersectsWith(target) && !ExcludeFromCapture())
                WindowState = FormWindowState.Minimized;
            await Task.Delay(150);
            recorder = new Recorder(); await recorder.Start(target, mic.Checked, system.Checked, output);
            timer.Start(); UpdateFrame();
        }
        catch (Exception ex) { recorder = null; SetWindowDisplayAffinity(Handle, 0); ShowError(ex); }
        finally { busy = false; SetControls(); RefreshStatus(); if (recorder == null) UpdateFrame(); }
    }
    async Task PauseResume()
    {
        if (busy || recorder == null) return;
        busy = true; SetControls(); status.Text = recorder.IsPaused ? "Devam ediliyor…" : "Duraklatılıyor…";
        try { if (recorder.IsPaused) await recorder.Resume(); else await recorder.Pause(); }
        catch (Exception ex) { ShowError(ex); }
        finally { busy = false; UpdateFrame(); SetControls(); RefreshStatus(); }
    }
    async Task End(bool cancel = false, bool confirmed = false)
    {
        if (busy || recorder == null) return;
        busy = true; SetControls();
        if (cancel && !confirmed && MessageBox.Show(this, "Bu kaydın tüm bölümleri silinsin mi?", "Kaydı iptal et", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        { busy = false; SetControls(); return; }
        timer.Stop(); status.Text = cancel ? "İptal ediliyor…" : "MP4 hazırlanıyor…";  frame?.Hide();
        var r = recorder;
        try { if (cancel) { await r.Discard(); status.Text = "Kayıt iptal edildi."; time.Text = "00:00:00"; return; } await r.Stop(); status.Text = "Kaydedildi · " + Path.GetFileName(r.Output); status.ForeColor = Theme.Accent; }
        catch (Exception ex) { ShowError(ex); }
        finally { recorder = null; busy = false; SetWindowDisplayAffinity(Handle, 0); pause.Text = "Ⅱ Duraklat"; SetControls(); UpdateFrame(); WindowState = FormWindowState.Normal; Show(); Activate(); }
    }
    void ShowError(Exception ex) { WindowState = FormWindowState.Normal; Show(); status.Text = "İşlem tamamlanamadı."; MessageBox.Show(this, ex.Message, "FrameTrail", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    protected override void WndProc(ref Message m) { if (m.Msg == 0x0312) { if (m.WParam.ToInt32() == 1) _ = End(); else if (m.WParam.ToInt32() == 2) _ = PauseResume(); return; } base.WndProc(ref m); }
}

sealed class RecordingFrame : Form
{
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x20 | 0x80; return p; } }
    public RecordingFrame(Rectangle area, Color color)
    {
        Text = "Kayıt alanı çerçevesi"; AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true;
        // Clip the outer border to this monitor. Never paint a captured pixel.
        var outer = Rectangle.Intersect(Rectangle.Inflate(area, 3, 3), Screen.FromRectangle(area).Bounds);
        Bounds = outer;
        BackColor = color;
        var ring = new Region(ClientRectangle);
        ring.Exclude(new Rectangle(area.X - outer.X, area.Y - outer.Y, area.Width, area.Height));
        Region = ring;
        Shown += (_, _) => { if (Bounds != outer) Hide(); };
    }
}

sealed class Countdown : Form
{
    protected override bool ShowWithoutActivation => true;
    int number = 3;
    public Countdown(Rectangle target)
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true; ShowInTaskbar = false; BackColor = Theme.Background;
        int size = Math.Clamp(Math.Min(target.Width, target.Height) * 2 / 3, 80, 340);
        Bounds = new Rectangle(target.Left + (target.Width-size)/2, target.Top + (target.Height-size)/2, size, size);
        using var circle = new System.Drawing.Drawing2D.GraphicsPath();
        circle.AddEllipse(ClientRectangle); Region = new Region(circle);
        DoubleBuffered = true;
    }
    public void Number(int n) { number = n; Refresh(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var glyph = new System.Drawing.Drawing2D.GraphicsPath();
        using var family = new FontFamily("Segoe UI");
        glyph.AddString(number.ToString(), family, (int)FontStyle.Bold, ClientSize.Height * .62f,
            PointF.Empty, StringFormat.GenericTypographic);
        var ink = glyph.GetBounds();
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.TranslateTransform((ClientSize.Width - ink.Width) / 2 - ink.Left,
            (ClientSize.Height - ink.Height) / 2 - ink.Top);
        using var brush = new SolidBrush(Theme.Accent);
        e.Graphics.FillPath(brush, glyph);
    }
}
