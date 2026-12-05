// VonsI — the window that starts the pack.
//
// One job: let someone set their game folder and their graphics settings
// without touching a command file, then launch. Settings are written to
// data\launcher.ini, which VonsI.cmd reads (it only fills in what is missing,
// so the window and the command file can never fight each other).
//
// Everything is drawn by the program itself, and every hover, press and page
// change is animated by one timer, so the window does not snap between states.
//
// Build: launcher-gui\build.cmd   (csc from the .NET Framework, no SDK needed)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Runs the engine's own `shaders` command: every shader the title ships is
// translated into the cache ahead of time, so a run does not have to. Output is
// captured line by line, because that is the only honest sign of progress.
sealed class ShaderRunner
{
    readonly object gate = new object();
    readonly Action onChanged;
    public readonly List<string> Lines = new List<string>();
    public bool Running;
    public int ExitCode = int.MinValue;
    Process proc;

    public ShaderRunner(Action onChanged)
    {
        this.onChanged = onChanged;
    }

    public bool Start(string exe, string folder)
    {
        lock (gate) { if (Running) return false; }
        ProcessStartInfo psi = new ProcessStartInfo(exe, "shaders " + Quote(folder));
        psi.UseShellExecute = false;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.CreateNoWindow = true;
        psi.WorkingDirectory = Program.Root;
        psi.EnvironmentVariables["VICTORY_CACHE_DIR"] = Path.Combine(Program.Root, "cache");
        psi.EnvironmentVariables["VICTORY_DATA_DIR"] = Path.Combine(Program.Root, "data");

        proc = new Process();
        proc.StartInfo = psi;
        proc.EnableRaisingEvents = true;
        proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { Add(e.Data); };
        proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { Add(e.Data); };
        proc.Exited += delegate
        {
            lock (gate)
            {
                Running = false;
                try { ExitCode = proc.ExitCode; } catch { ExitCode = -1; }
            }
            Notify();
        };

        Add("$ victory shaders \"" + folder + "\"");
        try { proc.Start(); }
        catch (Exception ex)
        {
            Add("Could not start the engine: " + ex.Message);
            return false;
        }
        lock (gate) { Running = true; }
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        Notify();
        return true;
    }

    public void Stop()
    {
        Process p;
        lock (gate) { p = proc; }
        if (p == null) return;
        try { if (!p.HasExited) p.Kill(); } catch { }
        Add("Stopped by you.");
    }

    public List<string> Snapshot()
    {
        List<string> copy;
        lock (gate) { copy = new List<string>(Lines); }
        return copy;
    }

    public bool WaitForExit(int timeoutMs)
    {
        Process p;
        lock (gate) { p = proc; }
        if (p == null) return false;
        return p.WaitForExit(timeoutMs);
    }

    void Add(string line)
    {
        if (line == null) return;
        lock (gate)
        {
            Lines.Add(line.TrimEnd());
            if (Lines.Count > 400) Lines.RemoveRange(0, Lines.Count - 400);
        }
        Notify();
    }

    void Notify()
    {
        if (onChanged != null) onChanged();
    }

    static string Quote(string path)
    {
        return "\"" + path.TrimEnd('\\') + "\"";
    }
}

sealed class Settings
{
    public string Mode = "1920x1080";
    public bool ThreeGb;
    public bool MouseLook = true;
    public double Sensitivity = 1.0;
    public bool InvertY;

    public static string PathOf()
    {
        return Path.Combine(Program.Root, Path.Combine("data", "launcher.ini"));
    }

    public static Settings Load()
    {
        Settings s = new Settings();
        string path = PathOf();
        try
        {
            if (!File.Exists(path)) return s;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                string val = line.Substring(eq + 1).Trim();
                if (key == "VICTORY_DISPLAY_MODE" && val.Length > 0) s.Mode = val;
                else if (key == "VICTORY_CARD_ROOM_FOR_TARGETS_MB") s.ThreeGb = true;
                else if (key == "VICTORY_MOUSE_LOOK")
                {
                    double look;
                    double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out look);
                    s.MouseLook = look > 0.0;
                }
                else if (key == "VICTORY_MOUSE_SENS")
                {
                    double sens;
                    if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out sens) && sens > 0.0) s.Sensitivity = sens;
                }
                else if (key == "VICTORY_MOUSE_INVERT_Y") s.InvertY = val == "1";
            }
        }
        catch
        {
            // A settings file that cannot be read is a settings file with no
            // settings: the defaults above are what the pack would have used.
        }
        return s;
    }

    public void Save()
    {
        string path = PathOf();
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        StringBuilder text = new StringBuilder();
        text.AppendLine("rem Written by VonsI.exe. VonsI.cmd reads this before its own defaults.");
        text.AppendLine("VICTORY_DISPLAY_MODE=" + Mode);
        text.AppendLine("VICTORY_WINDOW_MAX=" + Mode);
        // The engine's own switch takes dots of mouse per poll, 0.08 being what
        // it uses when nothing is set, so writing 1 here would steer 12x faster.
        text.AppendLine("VICTORY_MOUSE_LOOK=" + (MouseLook ? "0.08" : "0"));
        text.AppendLine("VICTORY_MOUSE_SENS=" + Sensitivity.ToString("0.00", CultureInfo.InvariantCulture));
        text.AppendLine("VICTORY_MOUSE_INVERT_Y=" + (InvertY ? "1" : "0"));
        if (ThreeGb)
        {
            text.AppendLine("VICTORY_CARD_ROOM_FOR_TARGETS_MB=1024");
            text.AppendLine("VICTORY_TEXTURE_BUDGET_MB=800");
            text.AppendLine("VICTORY_TEXTURE_ROOM_PERCENT=85");
        }
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }

    public string Summary()
    {
        return Mode + "  ·  " + (ThreeGb ? "3 GB card preset" : "standard preset") + "  ·  mouse look " + (MouseLook ? "on" : "off");
    }
}

static class Program
{
    internal static string Root;

    [STAThread]
    static int Main(string[] args)
    {
        Root = AppDomain.CurrentDomain.BaseDirectory;
        while (Root.Length > 3 && (Root.EndsWith("\\") || Root.EndsWith("/"))) Root = Root.Substring(0, Root.Length - 1);

        // Both take an output path: this is a window program, so it has no
        // console of its own to print to.
        if (args.Length > 1 && args[0] == "--selftest") return SelfTest(args[1]);
        if (args.Length > 1 && args[0] == "--shot") return Shot(args[1], args.Length > 2 ? args[2] : "play");
        if (args.Length > 1 && args[0] == "--clicktest") return ClickTest(args[1]);
        if (args.Length > 2 && args[0] == "--shadertest") return ShaderTest(args[1], args[2]);

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
        return 0;
    }

    internal static string GameDir()
    {
        try
        {
            string saved = Path.Combine(Root, Path.Combine("data", "game-dir.txt"));
            if (File.Exists(saved))
            {
                string d = File.ReadAllText(saved).Trim().Trim('"');
                if (d.Length > 0 && File.Exists(Path.Combine(d, "game_scarlett_master.exe"))) return d;
            }
        }
        catch { }
        string here = Path.Combine(Root, "game");
        if (File.Exists(Path.Combine(here, "game_scarlett_master.exe"))) return here;
        return "";
    }

    internal static string EngineExe()
    {
        string visual = Path.Combine(Root, Path.Combine("engine", Path.Combine("target", Path.Combine("x86_64-pc-windows-msvc", Path.Combine("release", "victory.exe")))));
        if (File.Exists(visual)) return visual;
        string host = Path.Combine(Root, Path.Combine("engine", Path.Combine("target", Path.Combine("release", "victory.exe"))));
        if (File.Exists(host)) return host;
        return "";
    }

    internal static string CrashLog()
    {
        string local = Path.Combine(Root, Path.Combine("logs", "crashes.log"));
        if (File.Exists(local)) return local;
        try
        {
            string data = Path.Combine(Root, "data");
            if (Directory.Exists(data))
            {
                foreach (string dir in Directory.GetDirectories(data))
                {
                    string f = Path.Combine(dir, "crashes.log");
                    if (File.Exists(f)) return f;
                }
            }
        }
        catch { }
        return "";
    }

    static int SelfTest(string outPath)
    {
        StringBuilder log = new StringBuilder();
        log.AppendLine("root=" + Root);
        string game = GameDir();
        string engine = EngineExe();
        log.AppendLine("game=" + (game.Length > 0 ? game : "(not set)"));
        log.AppendLine("engine=" + (engine.Length > 0 ? engine : "(not built)"));
        Settings s = new Settings();
        s.Mode = "2560x1440";
        s.ThreeGb = true;
        s.MouseLook = false;
        s.Sensitivity = 1.35;
        s.InvertY = true;
        string real = Settings.PathOf();
        string backup = null;
        try
        {
            Directory.CreateDirectory(Path.Combine(Root, "data"));
            if (File.Exists(real)) backup = File.ReadAllText(real);
            s.Save();
            log.AppendLine("--- " + real + " ---");
            log.Append(File.ReadAllText(real));
            Settings back = Settings.Load();
            log.AppendLine("readback mode=" + back.Mode + " threegb=" + back.ThreeGb + " look=" + back.MouseLook
                + " sens=" + back.Sensitivity.ToString("0.00", CultureInfo.InvariantCulture) + " invert=" + back.InvertY);
        }
        finally
        {
            if (backup != null) File.WriteAllText(real, backup);
            else if (File.Exists(real)) File.Delete(real);
        }
        File.WriteAllText(outPath, log.ToString());
        return 0;
    }

    // Runs the same translation the Shaders page runs, on whatever folder it is
    // given, and writes the engine's output to a file: proof that the button
    // does the work and not only looks like it would.
    static int ShaderTest(string folder, string outPath)
    {
        StringBuilder log = new StringBuilder();
        string engine = EngineExe();
        log.AppendLine("engine=" + (engine.Length > 0 ? engine : "(not built)"));
        log.AppendLine("folder=" + folder);
        if (engine.Length == 0)
        {
            File.WriteAllText(outPath, log.ToString());
            return 1;
        }
        ShaderRunner runner = new ShaderRunner(null);
        bool started = runner.Start(engine, folder);
        bool finished = started && runner.WaitForExit(300000);
        log.AppendLine("started=" + started + " finished=" + finished + " exit=" + runner.ExitCode);
        foreach (string line in runner.Snapshot()) log.AppendLine(line);
        log.AppendLine("running=" + runner.Running);
        File.WriteAllText(outPath, log.ToString());
        return 0;
    }

    // Presses the painted buttons in process, so the hit rectangles are checked
    // without a mouse: this is the only way to prove the Change buttons act.
    static int ClickTest(string outPath)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        StringBuilder log = new StringBuilder();
        MainForm form = new MainForm("play");
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-4000, -4000);
        form.SettleForShot = true;
        form.Show();
        form.ForcePaint();
        log.AppendLine(form.ClickOn("changeFolder") + "   (the dialog is not opened by this test)");
        log.AppendLine(form.ClickOn("changeGfx"));
        form.ForcePaint();
        log.AppendLine("settings controls visible: " + form.SettingsControlsVisible());
        log.AppendLine(form.ClickOn("back"));
        form.ForcePaint();
        log.AppendLine(form.ClickOn("setup"));
        form.ForcePaint();
        log.AppendLine(form.ClickOn("play"));
        form.ForcePaint();
        log.AppendLine("rects: " + form.HitList());
        form.Close();
        File.WriteAllText(outPath, log.ToString());
        return 0;
    }

    static int Shot(string path, string which)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        MainForm form = new MainForm(which);
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-4000, -4000);
        form.SettleForShot = true;
        form.Show();
        Application.DoEvents();
        System.Threading.Thread.Sleep(900);
        Application.DoEvents();
        using (Bitmap bmp = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
            bmp.Save(path, ImageFormat.Png);
        }
        form.Close();
        return 0;
    }
}

sealed class MainForm : Form
{
    // Graphite and amber, so the window is not a copy of the violet one.
    static readonly Color Back = Color.FromArgb(10, 14, 19);
    static readonly Color BackTop = Color.FromArgb(24, 31, 40);
    static readonly Color Card = Color.FromArgb(18, 24, 32);
    static readonly Color CardHot = Color.FromArgb(25, 33, 44);
    static readonly Color Edge = Color.FromArgb(36, 47, 61);
    static readonly Color Ink = Color.FromArgb(236, 241, 247);
    static readonly Color Muted = Color.FromArgb(140, 156, 174);
    static readonly Color Accent = Color.FromArgb(255, 176, 58);
    static readonly Color AccentDeep = Color.FromArgb(226, 106, 32);
    static readonly Color Ice = Color.FromArgb(111, 211, 255);
    static readonly Color Good = Color.FromArgb(85, 214, 154);
    static readonly Color Warn = Color.FromArgb(255, 176, 58);
    static readonly Color Bad = Color.FromArgb(255, 110, 96);

    readonly ComboBox cmbMode = new ComboBox();
    readonly ComboBox cmbPreset = new ComboBox();
    readonly CheckBox chkLook = new CheckBox();
    readonly CheckBox chkInvert = new CheckBox();
    readonly TrackBar trkSens = new TrackBar();

    readonly ShaderRunner shaders;
    readonly Timer anim = new Timer();
    readonly Dictionary<string, float> hot = new Dictionary<string, float>();
    readonly Dictionary<string, Rectangle> hit = new Dictionary<string, Rectangle>();

    Settings settings;
    internal string StartPage = "play";
    string page = "play";
    string hoverId = "";
    string pressId = "";
    string statusNote = "";
    float pageIn = 1f;
    float fade = 0f;

    internal bool SettleForShot;

    public MainForm(string startPage = "play")
    {
        StartPage = startPage;
        settings = Settings.Load();
        shaders = new ShaderRunner(OnShadersChanged);

        Text = "VonsI";
        ClientSize = new Size(1000, 640);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Back;
        DoubleBuffered = true;
        KeyPreview = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        cmbMode.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbMode.Items.AddRange(new object[] { "1280x720", "1600x900", "1920x1080", "2560x1440", "3840x2160" });
        cmbMode.FlatStyle = FlatStyle.Flat;
        cmbMode.BackColor = Color.FromArgb(28, 36, 47);
        cmbMode.ForeColor = Ink;
        cmbMode.Visible = false;
        cmbMode.SelectedIndexChanged += delegate
        {
            if (cmbMode.SelectedItem == null) return;
            settings.Mode = cmbMode.SelectedItem.ToString();
            SaveAndRefresh();
        };
        Controls.Add(cmbMode);

        cmbPreset.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbPreset.Items.AddRange(new object[] { "Standard", "3 GB card" });
        cmbPreset.FlatStyle = FlatStyle.Flat;
        cmbPreset.BackColor = Color.FromArgb(28, 36, 47);
        cmbPreset.ForeColor = Ink;
        cmbPreset.Visible = false;
        cmbPreset.SelectedIndexChanged += delegate
        {
            settings.ThreeGb = cmbPreset.SelectedIndex == 1;
            SaveAndRefresh();
        };
        Controls.Add(cmbPreset);

        chkLook.Text = "Mouse look";
        chkLook.ForeColor = Ink;
        chkLook.BackColor = Card;
        chkLook.FlatStyle = FlatStyle.Flat;
        chkLook.Visible = false;
        chkLook.CheckedChanged += delegate { settings.MouseLook = chkLook.Checked; SaveAndRefresh(); };
        Controls.Add(chkLook);

        chkInvert.Text = "Invert mouse Y";
        chkInvert.ForeColor = Ink;
        chkInvert.BackColor = Card;
        chkInvert.FlatStyle = FlatStyle.Flat;
        chkInvert.Visible = false;
        chkInvert.CheckedChanged += delegate { settings.InvertY = chkInvert.Checked; SaveAndRefresh(); };
        Controls.Add(chkInvert);

        trkSens.Minimum = 4;
        trkSens.Maximum = 20;
        trkSens.TickStyle = TickStyle.None;
        trkSens.BackColor = Card;
        trkSens.Visible = false;
        trkSens.ValueChanged += delegate
        {
            settings.Sensitivity = trkSens.Value / 10.0;
            SaveAndRefresh();
        };
        Controls.Add(trkSens);

        ApplyToControls();
        if (StartPage != "play") SetPage(StartPage);

        if (!SettleForShot)
        {
            Opacity = 0.0;
            anim.Interval = 16;
            anim.Tick += OnAnim;
            anim.Start();
        }
    }

    void ApplyToControls()
    {
        int index = cmbMode.Items.IndexOf(settings.Mode);
        cmbMode.SelectedIndex = index >= 0 ? index : 2;
        cmbPreset.SelectedIndex = settings.ThreeGb ? 1 : 0;
        chkLook.Checked = settings.MouseLook;
        chkInvert.Checked = settings.InvertY;
        int v = (int)Math.Round(settings.Sensitivity * 10.0);
        if (v < trkSens.Minimum) v = trkSens.Minimum;
        if (v > trkSens.Maximum) v = trkSens.Maximum;
        trkSens.Value = v;
    }

    void SaveAndRefresh()
    {
        try { settings.Save(); }
        catch (Exception ex) { statusNote = "Could not save the settings: " + ex.Message; }
        Invalidate();
    }

    void SetPage(string which)
    {
        page = which;
        pageIn = 0f;
        bool s = which == "settings";
        cmbMode.Visible = s;
        cmbPreset.Visible = s;
        chkLook.Visible = s;
        chkInvert.Visible = s;
        trkSens.Visible = s;
        ApplyToControls();
        Invalidate();
    }

    // ---- animation -----------------------------------------------------

    void OnAnim(object sender, EventArgs e)
    {
        bool dirty = false;

        if (fade < 1f)
        {
            fade = Math.Min(1f, fade + 0.09f);
            Opacity = fade;
            dirty = true;
        }
        if (pageIn < 1f)
        {
            pageIn = Math.Min(1f, pageIn + 0.14f);
            dirty = true;
        }

        List<string> ids = new List<string>(hit.Keys);
        if (hoverId.Length > 0 && !ids.Contains(hoverId)) ids.Add(hoverId);
        foreach (string id in ids)
        {
            float current;
            hot.TryGetValue(id, out current);
            float target = id == hoverId ? 1f : 0f;
            if (Math.Abs(current - target) < 0.01f)
            {
                if (current != target)
                {
                    hot[id] = target;
                    dirty = true;
                }
                continue;
            }
            hot[id] = current + (target - current) * 0.22f;
            dirty = true;
        }

        if (dirty) Invalidate();
    }

    float Hot(string id)
    {
        float v;
        return hot.TryGetValue(id, out v) ? v : 0f;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        anim.Stop();
        anim.Dispose();
        // A translation that outlived the window would keep the CPU busy with
        // nothing on screen to stop it.
        if (shaders.Running) shaders.Stop();
        base.OnFormClosed(e);
    }

    // ---- painting ------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        hit.Clear();

        using (LinearGradientBrush b = new LinearGradientBrush(ClientRectangle, BackTop, Back, 90f))
            g.FillRectangle(b, ClientRectangle);

        DrawHeader(g);
        DrawRail(g);

        // the page slides in a few pixels while it fades, instead of snapping
        float offset = (1f - pageIn) * (1f - pageIn) * 16f;
        GraphicsState state = g.Save();
        g.TranslateTransform(0, offset);
        if (page == "play") DrawPlay(g);
        else if (page == "shaders") DrawShaders(g);
        else DrawSettings(g);
        g.Restore(state);

        DrawFooter(g);
    }

    void DrawHeader(Graphics g)
    {
        using (Font f = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString("VONSI", f, b, 24, 17);
        }
        using (Font f = new Font("Segoe UI", 7.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("1.0", f, b, 90, 23);
            g.DrawString("Project 6 on a PC", f, b, 114, 23);
        }
        Nav(g, "min", "–", new Rectangle(934, 15, 26, 26), false);
        Nav(g, "close", "×", new Rectangle(966, 15, 26, 26), false);
    }

    void DrawRail(Graphics g)
    {
        Rectangle rail = new Rectangle(20, 76, 72, 452);
        FillCard(g, "rail", rail, 18, 0f);
        NavItem(g, "play", "Play", new Rectangle(28, 92, 56, 62), page == "play", true);
        NavItem(g, "shaders", "Shaders", new Rectangle(28, 162, 56, 62), page == "shaders", false);
        NavItem(g, "setup", "Setup", new Rectangle(28, 232, 56, 62), page == "settings", false);
        using (Font f = new Font("Segoe UI", 7f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString("VonsI", f, b, new RectangleF(20, 492, 72, 14), c);
        }
    }

    void NavItem(Graphics g, string id, string label, Rectangle r, bool active, bool playGlyph)
    {
        hit[id] = r;
        float h = Hot(id);
        int alpha = active ? 56 : (int)(h * 26);
        using (GraphicsPath p = Round(r, 14))
        {
            if (alpha > 0)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 255, 176, 58))) g.FillPath(b, p);
            if (active)
                using (Pen pen = new Pen(Color.FromArgb(120, Accent), 1f)) g.DrawPath(pen, p);
        }
        Color glyphColour = active ? Accent : (h > 0.5f ? Ink : Muted);
        Rectangle glyph = new Rectangle(r.X + 16, r.Y + 10, 24, 24);
        using (Pen pen = new Pen(glyphColour, 1.7f))
        {
            pen.LineJoin = LineJoin.Round;
            if (playGlyph)
            {
                Point[] tri = new Point[] { new Point(glyph.X + 8, glyph.Y + 5), new Point(glyph.X + 19, glyph.Y + 12), new Point(glyph.X + 8, glyph.Y + 19) };
                g.DrawPolygon(pen, tri);
            }
            else
            {
                g.DrawEllipse(pen, glyph.X + 8, glyph.Y + 3, 9, 9);
                g.DrawLine(pen, glyph.X + 4, glyph.Y + 21, glyph.X + 21, glyph.Y + 21);
                g.DrawLine(pen, glyph.X + 7, glyph.Y + 14, glyph.X + 7, glyph.Y + 21);
                g.DrawLine(pen, glyph.X + 18, glyph.Y + 14, glyph.X + 18, glyph.Y + 21);
            }
        }
        using (Font f = new Font("Segoe UI", 7.5f, active ? FontStyle.Bold : FontStyle.Regular))
        using (SolidBrush b = new SolidBrush(active ? Ink : (h > 0.5f ? Ink : Muted)))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString(label, f, b, new RectangleF(r.X, r.Y + 38, r.Width, 16), c);
        }
    }

    void DrawPlay(Graphics g)
    {
        string game = Program.GameDir();
        string engine = Program.EngineExe();
        bool ready = game.Length > 0 && engine.Length > 0;

        Rectangle hero = new Rectangle(108, 76, 868, 268);
        FillCard(g, "hero", hero, 18, 0f);

        Rectangle tile = new Rectangle(136, 104, 148, 212);
        using (GraphicsPath p = Round(tile, 16))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(13, 18, 24))) g.FillPath(b, p);
            using (Pen pen = new Pen(Color.FromArgb(90, Accent), 1.2f)) g.DrawPath(pen, p);
        }
        DrawMonogram(g, new Rectangle(tile.X + 14, tile.Y + 40, 120, 120));
        using (Font f = new Font("Segoe UI Semibold", 9f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString("VONSI", f, b, new RectangleF(tile.X, tile.Y + 172, tile.Width, 18), c);
        }
        using (Font f = new Font("Segoe UI", 7f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString("1.0", f, b, new RectangleF(tile.X, tile.Y + 190, tile.Width, 14), c);
        }

        using (Font f = new Font("Segoe UI", 8f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Accent))
        {
            g.DrawString("W E L C O M E   T O   V O N S I", f, b, 316, 118);
        }
        using (Font f = new Font("Segoe UI Semibold", 25f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(ready ? "READY TO PLAY" : "ONE STEP LEFT", f, b, 312, 140);
        }
        using (Font f = new Font("Segoe UI", 9f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            string line = ready
                ? "Engine built · game folder set · " + settings.Summary()
                : (game.Length == 0 ? "Pick your game folder to start. It must hold game_scarlett_master.exe."
                                    : "The engine is not built yet. Start once and it builds itself.");
            g.DrawString(line, f, b, new RectangleF(316, 194, 520, 44));
        }
        if (statusNote.Length > 0)
        {
            using (Font f = new Font("Segoe UI", 8f))
            using (SolidBrush b = new SolidBrush(Ice))
            {
                g.DrawString(statusNote, f, b, new RectangleF(316, 232, 520, 20));
            }
        }

        Rectangle c1 = new Rectangle(108, 360, 282, 118);
        Rectangle c2 = new Rectangle(400, 360, 282, 118);
        Rectangle c3 = new Rectangle(692, 360, 284, 118);
        FillCard(g, "cardGame", c1, 14, Hot("cardGame"));
        FillCard(g, "cardGfx", c2, 14, Hot("cardGfx"));
        FillCard(g, "cardStatus", c3, 14, Hot("cardStatus"));

        CardTitle(g, c1, "Game folder");
        CardValue(g, c1, game.Length > 0 ? "Verified" : "Not set yet", game.Length > 0 ? Good : Warn);
        CardNote(g, c1, game.Length > 0 ? ShortPath(game) : "VonsI.cmd asks on the first run too.");
        Action(g, "changeFolder", c1, "Change");

        CardTitle(g, c2, "Graphics");
        CardValue(g, c2, settings.Mode, Ink);
        CardNote(g, c2, settings.ThreeGb ? "3 GB card preset" : "Standard preset");
        Action(g, "changeGfx", c2, "Change");

        CardTitle(g, c3, "Status");
        CardValue(g, c3, engine.Length > 0 ? "Engine built" : "Builds on first start", engine.Length > 0 ? Good : Warn);
        CardNote(g, c3, Program.CrashLog().Length > 0 ? "A crash log is saved in logs\\" : "Rust and the build tools install themselves.");
        Action(g, "rebuild", c3, "Rebuild");
        SmallLink(g, "logs", "Logs", new Rectangle(c3.X + 20, c3.Y + c3.Height - 30, 44, 20));

        Rectangle bar = new Rectangle(108, 500, 868, 68);
        FillCard(g, "bar", bar, 16, 0f);
        using (Font f = new Font("Segoe UI", 9.5f))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(settings.Mode + "  ·  " + (settings.ThreeGb ? "3 GB profile" : "standard profile"), f, b, bar.X + 20, bar.Y + 13);
        }
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("Settings save themselves to data\\launcher.ini", f, b, bar.X + 20, bar.Y + 38);
        }
        PrimaryButton(g, "playButton", new Rectangle(bar.Right - 210, bar.Y + 12, 190, 44),
            ready ? "PLAY" : "START");
    }

    void DrawSettings(Graphics g)
    {
        Rectangle gfx = new Rectangle(108, 76, 868, 288);
        FillCard(g, "settingsGfx", gfx, 18, 0f);
        SectionTitle(g, gfx, "GRAPHICS");

        Place(cmbMode, gfx.X + 32, gfx.Y + 78, 200, 26);
        Place(cmbPreset, gfx.X + 268, gfx.Y + 78, 200, 26);
        chkLook.Location = new Point(gfx.X + 32, gfx.Y + 124);
        chkLook.Size = new Size(160, 24);
        chkInvert.Location = new Point(gfx.X + 268, gfx.Y + 124);
        chkInvert.Size = new Size(180, 24);
        trkSens.Location = new Point(gfx.X + 30, gfx.Y + 166);
        trkSens.Size = new Size(300, 45);

        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("Resolution", f, b, gfx.X + 32, gfx.Y + 58);
            g.DrawString("Card preset", f, b, gfx.X + 268, gfx.Y + 58);
            g.DrawString("Mouse sensitivity", f, b, gfx.X + 342, gfx.Y + 176);
        }
        using (Font f = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(settings.Sensitivity.ToString("0.0", CultureInfo.InvariantCulture) + "×", f, b, gfx.X + 458, gfx.Y + 172);
        }
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("The resolution is the reported mode and the window; the title draws its own scene size.", f, b, new RectangleF(gfx.X + 32, gfx.Y + 218, 800, 20));
            g.DrawString("The 3 GB preset keeps 1 GB for render targets instead of 3 GB and caps textures at 800 MB.", f, b, new RectangleF(gfx.X + 32, gfx.Y + 240, 800, 20));
        }

        Rectangle game = new Rectangle(108, 376, 868, 132);
        FillCard(g, "cardFolder", game, 18, Hot("cardFolder"));
        hit["changeFolder2"] = game;
        SectionTitle(g, game, "GAME FOLDER");
        string dir = Program.GameDir();
        using (Font f = new Font("Segoe UI", 9.5f))
        using (SolidBrush b = new SolidBrush(dir.Length > 0 ? Ink : Warn))
        {
            g.DrawString(dir.Length > 0 ? dir : "Not set: the first start asks for it.", f, b, new RectangleF(game.X + 32, game.Y + 56, 640, 40));
        }
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("Point this at your own copy: the folder that contains game_scarlett_master.exe.", f, b, new RectangleF(game.X + 32, game.Y + 88, 640, 30));
        }
        GhostButton(g, "changeFolder3", new Rectangle(game.Right - 158, game.Y + 46, 126, 36), "Change");

        GhostButton(g, "back", new Rectangle(108, 524, 150, 40), "Back to Play");
    }

    void DrawShaders(Graphics g)
    {
        string engine = Program.EngineExe();
        string game = Program.GameDir();
        bool canRun = engine.Length > 0 && game.Length > 0 && !shaders.Running;

        Rectangle top = new Rectangle(108, 76, 868, 178);
        FillCard(g, "shaderTop", top, 18, 0f);
        SectionTitle(g, top, "TRANSLATE THE SHADERS");

        using (Font f = new Font("Segoe UI Semibold", 15f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(shaders.Running ? "Translating…" : "Do the slow part once", f, b, top.X + 32, top.Y + 46);
        }
        using (Font f = new Font("Segoe UI", 8.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("The engine translates every shader it meets while the game runs. This runs the same translator over", f, b, top.X + 32, top.Y + 76);
            g.DrawString("your own files now and puts the result in the cache, so a run finds it there instead of waiting.", f, b, top.X + 32, top.Y + 92);
            g.DrawString("It reads your files and writes only the cache. Minutes, not seconds, and once per engine build.", f, b, top.X + 32, top.Y + 108);
        }

        string cache = CacheInfo();
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Ice))
        {
            g.DrawString(cache, f, b, new RectangleF(top.X + 32, top.Y + 130, 520, 18));
        }
        if (engine.Length == 0)
        {
            using (Font f = new Font("Segoe UI", 8f))
            using (SolidBrush b = new SolidBrush(Warn))
            {
                g.DrawString("The engine is not built yet: press Rebuild on the Play page first.", f, b, new RectangleF(top.X + 32, top.Y + 148, 620, 18));
            }
        }
        else if (game.Length == 0)
        {
            using (Font f = new Font("Segoe UI", 8f))
            using (SolidBrush b = new SolidBrush(Warn))
            {
                g.DrawString("No game folder yet: set it on the Play page first.", f, b, new RectangleF(top.X + 32, top.Y + 148, 620, 18));
            }
        }

        PrimaryButton(g, "runShaders", new Rectangle(top.Right - 210, top.Y + 52, 178, 40), "Translate now", canRun);
        GhostButton(g, "openCache", new Rectangle(top.Right - 210, top.Y + 104, 178, 34), "Open cache folder");
        if (shaders.Running)
        {
            GhostButton(g, "stopShaders", new Rectangle(top.Right - 210, top.Y + 104, 178, 34), "Stop");
        }

        Rectangle log = new Rectangle(108, 266, 868, 272);
        FillCard(g, "shaderLog", log, 18, 0f);
        SectionTitle(g, log, shaders.Running ? "WORKING" : "OUTPUT");

        using (Font f = new Font("Consolas", 8.5f))
        {
            int y = log.Y + 50;
            List<string> lines;
            lock (shaders) { lines = new List<string>(shaders.Lines); }
            if (lines.Count == 0)
            {
                using (SolidBrush b = new SolidBrush(Muted))
                {
                    g.DrawString("Nothing translated yet. \"Translate now\" runs the engine's own shaders command; its output appears here.", f, b, log.X + 32, y);
                }
            }
            else
            {
                int first = Math.Max(0, lines.Count - 16);
                for (int i = first; i < lines.Count; i++)
                {
                    bool last = i == lines.Count - 1 && shaders.Running;
                    Color colour = last ? Accent : (lines[i].StartsWith("  ") ? Muted : Ink);
                    using (SolidBrush b = new SolidBrush(colour))
                    {
                        string text = lines[i];
                        if (text.Length > 118) text = text.Substring(0, 117) + "…";
                        g.DrawString(text, f, b, log.X + 32, y);
                    }
                    y += 15;
                }
            }
        }

        GhostButton(g, "back", new Rectangle(108, 552, 150, 34), "Back to Play");
    }

    // ---- small drawing helpers ------------------------------------------

    void Place(Control c, int x, int y, int w, int h)
    {
        c.Location = new Point(x, y);
        c.Size = new Size(w, h);
    }

    void FillCard(Graphics g, string id, Rectangle r, int radius, float h)
    {
        hit[id] = r;
        Color fill = Lerp(Card, CardHot, h);
        using (GraphicsPath p = Round(r, radius))
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
            using (Pen pen = new Pen(Lerp(Edge, Color.FromArgb(120, Accent), h), 1f)) g.DrawPath(pen, p);
        }
    }

    void SectionTitle(Graphics g, Rectangle card, string text)
    {
        using (Font f = new Font("Segoe UI", 8f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString(text, f, b, card.X + 32, card.Y + 24);
        }
    }

    void CardTitle(Graphics g, Rectangle card, string text)
    {
        using (Font f = new Font("Segoe UI", 8.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString(text, f, b, card.X + 20, card.Y + 16);
        }
    }

    void CardValue(Graphics g, Rectangle card, string text, Color colour)
    {
        using (Font f = new Font("Segoe UI Semibold", 12.5f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(colour))
        {
            g.DrawString(text, f, b, new RectangleF(card.X + 20, card.Y + 40, card.Width - 40, 26));
        }
    }

    void CardNote(Graphics g, Rectangle card, string text)
    {
        using (Font f = new Font("Segoe UI", 7.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat nowrap = new StringFormat();
            nowrap.Trimming = StringTrimming.EllipsisCharacter;
            nowrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(text, f, b, new RectangleF(card.X + 20, card.Y + 70, card.Width - 40, 16), nowrap);
        }
    }

    void Action(Graphics g, string id, Rectangle card, string text)
    {
        Rectangle r = new Rectangle(card.Right - 92, card.Y + card.Height - 32, 74, 24);
        hit[id] = r;
        float h = Hot(id);
        using (GraphicsPath p = Round(r, 9))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(h > 0f ? (int)(28 + 60 * h) : 22, 255, 176, 58))) g.FillPath(b, p);
            using (Pen pen = new Pen(Color.FromArgb(70 + (int)(120 * h), Accent), 1f)) g.DrawPath(pen, p);
        }
        using (Font f = new Font("Segoe UI", 8f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString(text, f, b, r, c);
        }
    }

    void SmallLink(Graphics g, string id, string text, Rectangle r)
    {
        hit[id] = r;
        float h = Hot(id);
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Lerp(Muted, Ink, h)))
        {
            g.DrawString(text, f, b, r.X, r.Y + 2);
        }
        using (Pen pen = new Pen(Lerp(Color.FromArgb(60, Muted), Ink, h), 1f))
        {
            g.DrawLine(pen, r.X, r.Bottom, r.X + r.Width - 12, r.Bottom);
        }
    }

    void PrimaryButton(Graphics g, string id, Rectangle r, string text, bool enabled = true)
    {
        if (enabled) hit[id] = r;
        float h = enabled ? Hot(id) : 0f;
        if (!enabled)
        {
            using (GraphicsPath p = Round(r, 12))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 42, 56))) g.FillPath(b, p);
            using (Font f = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(110, 126, 142)))
            {
                StringFormat c = new StringFormat();
                c.Alignment = StringAlignment.Center;
                c.LineAlignment = StringAlignment.Center;
                g.DrawString("▶  " + text, f, b, r, c);
            }
            return;
        }
        Rectangle glowRect = Rectangle.Inflate(r, 3, 3);
        using (GraphicsPath p = Round(glowRect, 14))
        using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(26 + 40 * h), 255, 176, 58)))
        {
            g.FillPath(b, p);
        }
        using (GraphicsPath p = Round(r, 12))
        using (LinearGradientBrush b = new LinearGradientBrush(r,
            Lerp(Accent, Color.White, h * 0.18f), Lerp(AccentDeep, Accent, h * 0.5f), 20f))
        {
            g.FillPath(b, p);
        }
        using (Font f = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Color.FromArgb(26, 16, 6)))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString("▶  " + text, f, b, r, c);
        }
    }

    void GhostButton(Graphics g, string id, Rectangle r, string text)
    {
        hit[id] = r;
        float h = Hot(id);
        using (GraphicsPath p = Round(r, 10))
        {
            using (SolidBrush b = new SolidBrush(Lerp(Color.FromArgb(24, 32, 42), Color.FromArgb(38, 50, 64), h))) g.FillPath(b, p);
            using (Pen pen = new Pen(Lerp(Edge, Accent, h), 1f)) g.DrawPath(pen, p);
        }
        using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString(text, f, b, r, c);
        }
    }

    void Nav(Graphics g, string id, string glyph, Rectangle r, bool accent)
    {
        hit[id] = r;
        float h = Hot(id);
        Color c = accent ? Accent : Lerp(Muted, Ink, h);
        using (Font f = new Font("Segoe UI", 11f))
        using (SolidBrush b = new SolidBrush(c))
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            g.DrawString(glyph, f, b, r, sf);
        }
    }

    // The monogram is measured, then drawn at the size that fits the tile, so
    // it never gets clipped and its edges stay smooth (the icon file is 32px
    // and turns to mush when it is stretched).
    void DrawMonogram(Graphics g, Rectangle r)
    {
        const int Size = 512; // drawn big, then scaled down: clean edges
        using (Bitmap art = new Bitmap(Size, Size, PixelFormat.Format32bppArgb))
        {
            using (Graphics ga = Graphics.FromImage(art))
            {
                ga.SmoothingMode = SmoothingMode.AntiAlias;
                ga.TextRenderingHint = TextRenderingHint.AntiAlias;
                ga.Clear(Color.Transparent);

                using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
                using (Font probe = new Font("Segoe UI Semibold", 100f, FontStyle.Bold, GraphicsUnit.Point))
                {
                    SizeF measured = ga.MeasureString("VI", probe, PointF.Empty, sf);
                    if (measured.Width <= 0f || measured.Height <= 0f) return;

                    float scale = Math.Min(Size * 0.78f / measured.Width, Size * 0.62f / measured.Height);
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    RectangleF box = new RectangleF(0, 0, Size, Size);

                    using (Font fitted = new Font("Segoe UI Semibold", 100f * scale, FontStyle.Bold, GraphicsUnit.Point))
                    {
                        using (SolidBrush shadow = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                        {
                            RectangleF shifted = new RectangleF(0, Size * 0.025f, Size, Size);
                            ga.DrawString("VI", fitted, shadow, shifted, sf);
                        }
                        using (LinearGradientBrush fill = new LinearGradientBrush(box,
                            Color.FromArgb(255, 118, 66), Color.FromArgb(255, 200, 84), 55f))
                        {
                            ga.DrawString("VI", fitted, fill, box, sf);
                        }
                    }
                }
            }
            g.DrawImage(art, r);
        }
    }

    void DrawFooter(Graphics g)
    {
        using (Font f = new Font("Segoe UI", 7.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("VonsI by The-fonso-bloss  ·  a free community project  ·  bring your own copy of the game",
                f, b, 24, 606);
        }
    }

    static GraphicsPath Round(Rectangle r, int radius)
    {
        GraphicsPath p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static Color Lerp(Color a, Color b, float t)
    {
        if (t <= 0f) return a;
        if (t >= 1f) return b;
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    static string ShortPath(string path)
    {
        if (path.Length <= 34) return path;
        return "…" + path.Substring(path.Length - 33);
    }

    // ---- interaction ---------------------------------------------------

    internal void ForcePaint()
    {
        using (Bitmap b = new Bitmap(Width, Height)) DrawToBitmap(b, new Rectangle(0, 0, Width, Height));
    }

    internal string ClickOn(string id)
    {
        Rectangle r;
        if (!hit.TryGetValue(id, out r)) return id + ": no rectangle (not drawn on this page)";
        if (id == "changeFolder" || id == "changeFolder2" || id == "changeFolder3")
            return id + ": rectangle " + r + " (the folder dialog is skipped in this test)";
        Point p = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        string before = page;
        OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0));
        string captured = pressId;
        string under = HitAt(p);
        OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0));
        return id + ": clicked " + p + ", pressed=\"" + captured + "\", under=\"" + under + "\", page " + before + " -> " + page;
    }

    internal bool SettingsControlsVisible()
    {
        return cmbMode.Visible && cmbPreset.Visible && trkSens.Visible;
    }

    internal string HitList()
    {
        StringBuilder text = new StringBuilder();
        foreach (KeyValuePair<string, Rectangle> pair in hit)
        {
            if (text.Length > 0) text.Append(", ");
            text.Append(pair.Key);
        }
        return text.ToString();
    }

    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    // The smallest rectangle under the pointer wins. Without this a card is
    // found before the button drawn on top of it, and the button does nothing.
    string HitAt(Point p)
    {
        string best = "";
        int bestArea = int.MaxValue;
        foreach (KeyValuePair<string, Rectangle> pair in hit)
        {
            if (!pair.Value.Contains(p)) continue;
            int area = pair.Value.Width * pair.Value.Height;
            if (area < bestArea)
            {
                bestArea = area;
                best = pair.Key;
            }
        }
        return best;
    }

    static bool Actionable(string id)
    {
        return id == "play" || id == "setup" || id == "back" || id == "playButton" || id == "rebuild"
            || id == "logs" || id == "changeFolder" || id == "changeFolder2" || id == "changeFolder3"
            || id == "changeGfx" || id == "min" || id == "close";
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (SettleForShot) return;
        string id = HitAt(e.Location);
        if (id != hoverId)
        {
            hoverId = id;
            Cursor = Actionable(id) ? Cursors.Hand : Cursors.Default;
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hoverId = "";
        Cursor = Cursors.Default;
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && e.Y <= 56 && HitAt(e.Location).Length == 0)
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 0x2, 0);
            return;
        }
        pressId = HitAt(e.Location);
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        string id = pressId;
        pressId = "";
        if (e.Button == MouseButtons.Left && id.Length > 0 && id == HitAt(e.Location) && Actionable(id)) Act(id);
        base.OnMouseUp(e);
    }

    void Act(string id)
    {
        if (id == "close") { Close(); return; }
        if (id == "min") { WindowState = FormWindowState.Minimized; return; }
        if (id == "play") { if (page != "play") SetPage("play"); return; }
        if (id == "setup") { if (page != "settings") SetPage("settings"); return; }
        if (id == "back") { SetPage("play"); return; }
        if (id == "playButton") { Launch(); return; }
        if (id == "rebuild") { Rebuild(); return; }
        if (id == "logs") { OpenLogs(); return; }
        if (id == "changeGfx" || id == "changeGfx2") { SetPage("settings"); return; }
        if (id == "changeFolder" || id == "changeFolder2" || id == "changeFolder3") { PickFolder(); return; }
        if (id == "shaders") { if (page != "shaders") SetPage("shaders"); return; }
        if (id == "runShaders") { RunShaders(); return; }
        if (id == "stopShaders") { shaders.Stop(); return; }
        if (id == "openCache") { OpenCache(); return; }
    }

    void PickFolder()
    {
        statusNote = "";
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "Pick the folder that contains game_scarlett_master.exe";
            dialog.ShowNewFolderButton = false;
            string current = Program.GameDir();
            if (current.Length > 0) dialog.SelectedPath = current;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            string dir = dialog.SelectedPath;
            if (!File.Exists(Path.Combine(dir, "game_scarlett_master.exe")))
            {
                MessageBox.Show(this,
                    "game_scarlett_master.exe is not in that folder.\n\nPick the folder that holds the game itself, not the one above it.",
                    "VonsI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string data = Path.Combine(Program.Root, "data");
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "game-dir.txt"), dir + Environment.NewLine);
            statusNote = "Game folder saved: " + dir;
            Invalidate();
        }
    }

    void Launch()
    {
        SaveAndRefresh();
        Start(VonsI(""));
    }

    void RunShaders()
    {
        string engine = Program.EngineExe();
        string game = Program.GameDir();
        if (engine.Length == 0 || game.Length == 0) { Invalidate(); return; }
        shaders.Start(engine, game);
        Invalidate();
    }

    void OpenCache()
    {
        string dir = Path.Combine(Program.Root, Path.Combine("cache", "shaders"));
        Directory.CreateDirectory(dir);
        try { Process.Start("explorer.exe", "\"" + dir + "\""); }
        catch (Exception ex) { statusNote = "Could not open the folder: " + ex.Message; Invalidate(); }
    }

    string CacheInfo()
    {
        string dir = Path.Combine(Program.Root, Path.Combine("cache", "shaders"));
        if (!Directory.Exists(dir)) return "Cache: empty, nothing translated yet.";
        try
        {
            string[] files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
            long bytes = 0;
            foreach (string file in files)
            {
                try { bytes += new FileInfo(file).Length; } catch { }
            }
            if (files.Length == 0) return "Cache: empty, nothing translated yet.";
            return "Cache: " + files.Length + " files, " + (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB in cache\\shaders";
        }
        catch (Exception ex)
        {
            return "Cache: cannot read it (" + ex.Message + ")";
        }
    }

    void OnShadersChanged()
    {
        try
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(Invalidate));
        }
        catch { }
    }

    void Rebuild()
    {
        SaveAndRefresh();
        Start(VonsI("--build"));
    }

    void OpenLogs()
    {
        string dir = Path.Combine(Program.Root, "logs");
        Directory.CreateDirectory(dir);
        try { Process.Start("explorer.exe", "\"" + dir + "\""); }
        catch (Exception ex) { statusNote = "Could not open the folder: " + ex.Message; Invalidate(); }
    }

    static string VonsI(string args)
    {
        return "\"" + Path.Combine(Program.Root, "VonsI.cmd") + "\"" + args;
    }

    static void Start(string command)
    {
        ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + command + "\"\"");
        psi.WorkingDirectory = Program.Root;
        psi.UseShellExecute = true;
        try { Process.Start(psi); }
        catch (Exception ex) { MessageBox.Show("Could not start: " + ex.Message, "VonsI"); }
    }
}
